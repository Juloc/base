using System.Net;
using Base.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>Several accounts on one browser (decision 1156, AUTH-20): add, switch, back, remove; a kept session answers no request; nothing without the option.</summary>
public class AccountSwitchTests
{
    private const string Sid = "startapp_sid", KeptCookie = "startapp_kept", Page = "/account-switch";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A browser: it keeps the cookies the answers set and sends them again.</summary>
    private sealed class Browser(StartAppKit kit)
    {
        public Dictionary<string, string> Jar { get; } = [];
        public Dictionary<string, string> Headers { get; } = [];          // the raw Set-Cookie headers, by name

        public string Cookie(string name) => Jar.GetValueOrDefault(name, "");
        public string[] Kept => Cookie(KeptCookie).Split('.', StringSplitOptions.RemoveEmptyEntries);
        public Browser Copy() { var b = new Browser(kit); foreach (var (k, v) in Jar) b.Jar[k] = v; return b; }

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r)
        {
            r.Headers.Remove("Cookie");
            if (Jar.Count > 0) r.Headers.Add("Cookie", string.Join("; ", Jar.Select(c => c.Key + "=" + c.Value)));
            var answer = await kit.Client.SendAsync(r, Ct);
            if (answer.Headers.TryGetValues("Set-Cookie", out var all))
                foreach (var header in all)
                {
                    var pair = header.Split(';')[0];
                    var name = pair[..pair.IndexOf('=')];
                    var value = pair[(name.Length + 1)..];
                    Headers[name] = header;
                    if (value.Length == 0) Jar.Remove(name); else Jar[name] = value;
                }
            return answer;
        }

        public Task<HttpResponseMessage> GetAsync(string url) => SendAsync(new HttpRequestMessage(HttpMethod.Get, url));

        /// <summary>A post of the switch page as the page's own form sends it: with the form token of the session in the cookie, when there is one.</summary>
        public async Task<HttpResponseMessage> MoveAsync(string what, Guid? id = null, string url = Page, string? token = "own", params (string, string)[] extra)
        {
            var fields = new List<KeyValuePair<string, string>> { new("do", what) };
            if (id is { } target) fields.Add(new("id", target.ToString("D")));
            var form = token != "own" ? token : Cookie(Sid).Length == 0 ? null : await kit.Db.ScalarAsync<string>("select form_token from sessions where hash = $1", SessionTokens.Hash(Cookie(Sid)));
            return await SendAsync(kit.Post(url, null, form, fields, extra: extra));
        }
    }

    private static Task<StartAppKit> StartAsync(TestDb db, Action<IServiceCollection>? services = null) =>
        StartAppKit.StartAsync(db, options: o => o with { SeveralAccounts = true }, configure: services is null ? null : b => services(b.Services));

    private static Task<Guid> SessionOf(TestDb db, Guid user) => db.ScalarAsync<Guid>("select id from sessions where user_id = $1", user);

    /// <summary>A sign-in with the person's own password makes a session and its cookie; here the session is made directly.</summary>
    private static void SignIn(Browser browser, TestPerson who) => browser.Jar[Sid] = who.Token;

    private static async Task<(Browser Browser, TestPerson Ann, TestPerson Ben)> TwoAsync(StartAppKit kit)
    {
        var ann = await kit.AddPersonAsync("ann", "member");
        var ben = await kit.AddPersonAsync("ben", "member");
        var browser = new Browser(kit);
        SignIn(browser, ann);
        var added = await browser.MoveAsync("add");
        Assert.Equal("/sign-in", added.Headers.Location!.OriginalString);
        SignIn(browser, ben);
        return (browser, ann, ben);
    }

    private static bool Works(HttpResponseMessage r) => r.StatusCode == HttpStatusCode.OK;

    private static async Task<bool> SignedIn(StartAppKit kit, string token) =>
        Works(await kit.Client.SendAsync(kit.Get("/account", token), Ct));

    [Fact]
    public async Task Adding_keeps_the_first_account_aside_and_it_answers_nothing()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var ann = await kit.AddPersonAsync("ann", "member");
        var browser = new Browser(kit);
        SignIn(browser, ann);

        var added = await browser.MoveAsync("add");

        Assert.Equal(HttpStatusCode.SeeOther, added.StatusCode);
        Assert.Equal("/sign-in", added.Headers.Location!.OriginalString);
        Assert.Equal("\"cache\"", added.Headers.GetValues("Clear-Site-Data").Single());          // never "storage": the worker and the push of the device stay
        Assert.Equal("", browser.Cookie(Sid));
        var kept = Assert.Single(browser.Kept);
        var header = browser.Headers[KeptCookie];
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", header, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where hash = $1 and parked is not null", SessionTokens.Hash(kept)));

        // neither the old cookie value nor the kept one opens anything: a page, the API, a live stream, the reading of a socket or a second process
        foreach (var token in new[] { ann.Token, kept })
        {
            Assert.False(await SignedIn(kit, token));
            var stream = kit.Get("/api/live/items", token);
            stream.Headers.Add("Sec-Fetch-Site", "same-origin");
            Assert.Equal(HttpStatusCode.Unauthorized, (await kit.Client.SendAsync(stream, HttpCompletionOption.ResponseHeadersRead, Ct)).StatusCode);
            var post = kit.Post("/preferences", new TestPerson(ann.Id, token, ann.FormToken), ann.FormToken, [new("scheme", "dark")]);
            Assert.Equal(HttpStatusCode.Unauthorized, (await kit.Client.SendAsync(post, Ct)).StatusCode);
            Assert.Null(await kit.App.Services.GetRequiredService<SessionStore>().ResolveAsync(token, rotate: false, Ct));
            Assert.Null(await new SessionReader(kit.App.Services.GetRequiredService<Npgsql.NpgsqlDataSource>()).ResolveAsync(token, Ct));
        }
        // the sign-in page offers the way back
        var signIn = await (await browser.GetAsync("/sign-in")).Content.ReadAsStringAsync(Ct);
        Assert.Contains("action=\"/account-switch\"", signIn);
        Assert.Contains("ann", signIn);
    }

    [Fact]
    public async Task A_switch_and_back_gives_each_a_new_cookie_value_and_both_are_in_the_history()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var keptBefore = browser.Kept.Single();
        // the account page offers the way too, as a whole page (a phone shows it in a window of the desk)
        Assert.Contains("href=\"/account-switch\" target=\"_top\"", await (await browser.GetAsync("/account")).Content.ReadAsStringAsync(Ct));
        var annSession = await SessionOf(db, ann.Id);

        var page = await (await browser.GetAsync(Page)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("ann", page);
        Assert.Contains("ben", page);
        Assert.Contains(annSession.ToString("D"), page);

        var switched = await browser.MoveAsync("switch", annSession);

        Assert.Equal("/", switched.Headers.Location!.OriginalString);
        Assert.Equal("\"cache\"", switched.Headers.GetValues("Clear-Site-Data").Single());
        var now = browser.Cookie(Sid);
        Assert.NotEqual(ann.Token, now);
        Assert.NotEqual(keptBefore, now);
        Assert.True(await SignedIn(kit, now));
        Assert.False(await SignedIn(kit, ann.Token));
        Assert.False(await SignedIn(kit, keptBefore));
        Assert.False(await SignedIn(kit, ben.Token));
        Assert.False(await SignedIn(kit, browser.Kept.Single()));
        Assert.NotEqual(ann.FormToken, await db.ScalarAsync<string>("select form_token from sessions where id = $1", annSession));
        Assert.Equal(2, await db.ScalarAsync<long>("select count(*) from account_audit where event = 'account.switched' and detail in ('from', 'to')"));

        var back = await browser.MoveAsync("switch", await SessionOf(db, ben.Id));
        Assert.Equal("/", back.Headers.Location!.OriginalString);
        Assert.True(await SignedIn(kit, browser.Cookie(Sid)));
        Assert.False(await SignedIn(kit, now));
        Assert.Equal(2, await db.ScalarAsync<long>("select count(*) from sessions"));
    }

    [Fact]
    public async Task Removing_ends_the_kept_session_on_the_server()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var removed = await browser.MoveAsync("remove", await SessionOf(db, ann.Id));
        Assert.Equal(Page, removed.Headers.Location!.OriginalString);
        Assert.Empty(browser.Kept);
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1", ann.Id));
        Assert.Equal(ben.Token, browser.Cookie(Sid));
    }

    [Fact]
    public async Task At_most_four_accounts_are_kept_besides_the_active_one()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var browser = new Browser(kit);
        for (var i = 1; i <= 4; i++)
        {
            SignIn(browser, await kit.AddPersonAsync("p" + i, "member"));
            await browser.MoveAsync("add");
        }
        var fifth = await kit.AddPersonAsync("p5", "member");
        SignIn(browser, fifth);
        Assert.Equal(4, browser.Kept.Length);
        var refused = await browser.MoveAsync("add");
        Assert.Equal(Page, refused.Headers.Location!.OriginalString);
        Assert.Equal(fifth.Token, browser.Cookie(Sid));
        Assert.Equal(4, browser.Kept.Length);
        var page = await (await browser.GetAsync(Page)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("value=\"add\"", page);
    }

    [Theory]
    [InlineData("update sessions set last_seen = now() - interval '31 days' where user_id = $1")]
    [InlineData("update users set state = 'blocked' where id = $1")]
    [InlineData("delete from sessions where user_id = $1")]
    [InlineData("delete from users where id = $1")]
    public async Task A_kept_account_that_is_expired_blocked_or_deleted_is_dropped_silently(string change)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var annSession = await SessionOf(db, ann.Id);
        await db.ExecAsync(change, ann.Id);

        var nothing = await browser.Copy().MoveAsync("switch", annSession);
        Assert.Equal(Page, nothing.Headers.Location!.OriginalString);
        Assert.False(nothing.Headers.Contains("Set-Cookie") && StartAppKit.SetCookie(nothing, Sid).Value is not null);
        var page = await browser.GetAsync(Page);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain(annSession.ToString("D"), await page.Content.ReadAsStringAsync(Ct));
        Assert.Empty(browser.Kept);
        Assert.Equal(ben.Token, browser.Cookie(Sid));
    }

    [Fact]
    public async Task A_foreign_session_id_and_a_tampered_cookie_change_nothing()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var stranger = await kit.AddPersonAsync("cid", "member");
        var strangerSession = await SessionOf(db, stranger.Id);

        foreach (var what in new[] { "switch", "remove" })
        {
            var answer = await browser.MoveAsync(what, strangerSession);
            Assert.Equal(Page, answer.Headers.Location!.OriginalString);
        }
        Assert.Equal(ben.Token, browser.Cookie(Sid));
        Assert.True(await SignedIn(kit, stranger.Token));

        // a cookie that names a session of somebody else needs that token; a made-up value, the stored hash and an active token are none
        foreach (var forged in new[] { "made-up", SessionTokens.Hash(browser.Kept.Single()), stranger.Token, "a b/../c" })
        {
            var other = browser.Copy();
            other.Jar[KeptCookie] = forged;
            var answer = await other.MoveAsync("switch", strangerSession);
            Assert.Null(StartAppKit.SetCookie(answer, Sid).Value);
            answer = await other.MoveAsync("switch", await SessionOf(db, ann.Id));
            Assert.Null(StartAppKit.SetCookie(answer, Sid).Value);
        }
        Assert.True(await SignedIn(kit, ben.Token));
    }

    [Fact]
    public async Task Without_the_form_token_from_another_origin_or_from_a_frame_nothing_moves()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var annSession = await SessionOf(db, ann.Id);

        foreach (var what in new[] { "switch", "add", "remove" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.MoveAsync(what, annSession, token: null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.MoveAsync(what, annSession, token: "made-up")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.MoveAsync(what, annSession, extra: [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Dest", "iframe"), ("Sec-Fetch-Mode", "navigate")])).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.MoveAsync(what, annSession, extra: [("Sec-Fetch-Site", "same-origin"), ("Sec-Fetch-Dest", "iframe"), ("Sec-Fetch-Mode", "navigate")])).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.MoveAsync(what, annSession, extra: [("Sec-Fetch-Site", "same-origin"), ("Sec-Fetch-Dest", "empty"), ("Sec-Fetch-Mode", "cors")])).StatusCode);
        }
        Assert.Equal(ben.Token, browser.Cookie(Sid));
        Assert.Single(browser.Kept);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await browser.SendAsync(new HttpRequestMessage(HttpMethod.Delete, Page))).StatusCode);
        // the page is never framed
        var page = await browser.GetAsync(Page);
        Assert.Contains("frame-ancestors 'none'", page.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Two_presses_at_once_end_in_one_state()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);
        var annSession = await SessionOf(db, ann.Id);
        var one = browser.Copy();
        var two = browser.Copy();

        var answers = await Task.WhenAll(one.MoveAsync("switch", annSession), two.MoveAsync("switch", annSession));

        var winners = answers.Where(a => StartAppKit.SetCookie(a, Sid).Value is { Length: > 0 }).ToList();
        var winner = Assert.Single(winners);
        Assert.Null(StartAppKit.SetCookie(answers.Single(a => a != winner), KeptCookie).Value);
        var won = StartAppKit.SetCookie(winner, Sid).Value!;
        Assert.True(await SignedIn(kit, won));
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where parked is null"));
        var kept = StartAppKit.SetCookie(winner, KeptCookie).Value!;
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where parked is not null and hash = $1", SessionTokens.Hash(kept)));
    }

    [Fact]
    public async Task A_sign_out_ends_the_active_one_only_and_shows_the_others_without_switching()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, ben) = await TwoAsync(kit);

        var out1 = await browser.MoveAsync("", url: "/sign-out");

        Assert.Equal(Page, out1.Headers.Location!.OriginalString);
        Assert.Equal("", browser.Cookie(Sid));
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1", ben.Id));
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1", ann.Id));
        var page = await (await browser.GetAsync(Page)).Content.ReadAsStringAsync(Ct);
        var annSession = await SessionOf(db, ann.Id);
        Assert.Contains(annSession.ToString("D"), page);
        var chosen = await browser.MoveAsync("switch", annSession);
        Assert.Equal("/", chosen.Headers.Location!.OriginalString);
        Assert.True(await SignedIn(kit, browser.Cookie(Sid)));
        // and the last one out leads to the sign-in
        Assert.Equal("/sign-in", (await browser.MoveAsync("", url: "/sign-out")).Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Signing_in_again_as_a_kept_person_ends_the_older_session()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var (browser, ann, _) = await TwoAsync(kit);
        await browser.MoveAsync("add");
        var again = await kit.Accounts.Sessions.CreateAsync(ann.Id, TestAccounts.Ip, "test agent", Ct);
        browser.Jar[Sid] = again;
        await browser.MoveAsync("add");
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1", ann.Id));
        Assert.Equal(2, browser.Kept.Length);
    }

    [Fact]
    public async Task The_hook_hears_of_every_account_that_leaves()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var heard = new Heard();
        await using var kit = await StartAsync(db, s => s.AddSingleton<IAccountSwitch>(heard));
        var (browser, ann, ben) = await TwoAsync(kit);
        var annSession = await SessionOf(db, ann.Id);
        var benSession = await SessionOf(db, ben.Id);
        await browser.MoveAsync("switch", annSession);
        await browser.MoveAsync("", url: "/sign-out");
        Assert.Equal([annSession, benSession, annSession], heard.Left.Select(l => l.SessionId));
        Assert.All(heard.Left, l => Assert.NotEmpty(l.Browser));
    }

    [Fact]
    public async Task An_app_without_the_option_has_neither_cookie_nor_page_nor_key()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("ann", "member");
        var browser = new Browser(kit);
        SignIn(browser, ann);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync(Page)).StatusCode);
        var home = await (await browser.GetAsync("/account")).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(Page, home);
        var signedOut = await browser.MoveAsync("", url: "/sign-out");
        Assert.Equal("/sign-in", signedOut.Headers.Location!.OriginalString);
        Assert.Null(StartAppKit.SetCookie(signedOut, KeptCookie).Header);
        Assert.DoesNotContain(Page, await (await browser.GetAsync("/sign-in")).Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_kept_account_counts_as_confirmed_no_longer_when_it_comes_back()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var ann = await kit.AddPersonAsync("ann", "member");
        var browser = new Browser(kit);
        SignIn(browser, ann);
        await db.ExecAsync("update sessions set confirmed_at = now() where user_id = $1", ann.Id);          // the passkey sign-in of a moment ago
        await browser.MoveAsync("add");
        await browser.MoveAsync("switch", await SessionOf(db, ann.Id));
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1 and confirmed_at is not null", ann.Id));
    }

    private sealed class Heard : IAccountSwitch
    {
        public List<AccountLeft> Left { get; } = [];
        public ValueTask LeavingAsync(AccountLeft left, CancellationToken ct) { Left.Add(left); return ValueTask.CompletedTask; }
    }
}
