using System.Net;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// Joining a person of the hub to an account the app already has (AUTH-13, docs/SIGN-IN-WITH-HUB.md), against the small hub of the tests: what proves the account, what the one press checks, and what stays of the account afterwards.
/// The "browser" of these tests keeps its cookies; the request from the hub carries only the cookie of the flow, as a browser withholds <c>SameSite=Strict</c> cookies from another site.
/// </summary>
public partial class HubPageTests
{
    private const string JoinCookie = "startapp_hubjoin";
    private const string JoinPage = "/sign-in/join";
    private const string WindowPath = "/sign-in/window?frame=1&next=%2F";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A session of the host's own system, as an app like Jularr brings it (<see cref="IHubJoinProof"/>).</summary>
    private sealed class HostSessions : IHubJoinProof
    {
        public const string Cookie = "host_session";

        public Dictionary<string, Guid> People { get; } = [];

        public ValueTask<Guid?> PersonAsync(HttpContext context, CancellationToken ct) =>
            new(context.Request.Cookies.TryGetValue(Cookie, out var v) && People.TryGetValue(v, out var id) ? id : (Guid?)null);
    }

    /// <summary>The app's hooks: what they were told, and whether the next new person is refused or fails.</summary>
    private sealed class Hooks : IRegistrationHook, IPersonChanged
    {
        public List<PersonJoined> Joined { get; } = [];
        public List<PersonChange> Changed { get; } = [];
        public bool Refuse { get; set; }
        public bool Throw { get; set; }

        public async ValueTask<Error?> JoinedAsync(SqlTx tx, PersonJoined joined, CancellationToken ct)
        {
            // a row of the app's own in the same transaction: it goes when the person goes
            await tx.ExecAsync("insert into user_settings (user_id, key, value) values ($1, 'test.hook', '1'::jsonb)", ct, joined.UserId);
            if (Throw) throw new InvalidOperationException("the app failed");
            if (Refuse) return Error.Conflict("test.no", "The app says no.");
            Joined.Add(joined);
            return null;
        }

        public Task ChangedAsync(PersonChange change, CancellationToken ct)
        {
            Changed.Add(change);
            return Task.CompletedTask;
        }
    }

    private sealed record Shown(HttpResponseMessage Response, string Body)
    {
        public HttpStatusCode Status => Response.StatusCode;

        public string? Target => Response.Headers.Location is { } location ? location.OriginalString
            : Regex.Match(Body, "http-equiv=\"refresh\" content=\"0;url=([^\"]*)") is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;

        public bool IsQuestion => Body.Contains("value=\"join\"", StringComparison.Ordinal);
        public bool IsChoice => Body.Contains("value=\"new\"", StringComparison.Ordinal);
        public string Field(string name) => WebUtility.HtmlDecode(Regex.Match(Body, $"name=\"{name}\" value=\"([^\"]*)\"").Groups[1].Value);
        public string Opener => Response.Headers.TryGetValues("Cross-Origin-Opener-Policy", out var v) ? v.Single() : "";
    }

    private sealed class Tab(World w)
    {
        public Dictionary<string, string> Jar { get; } = [];

        public bool SignedIn => Jar.ContainsKey(StartAppKit.Cookie);

        public Tab With(TestPerson who)
        {
            Jar[StartAppKit.Cookie] = who.Token;
            return this;
        }

        public async Task<Shown> SendAsync(HttpRequestMessage request, string[]? only = null)
        {
            var cookie = string.Join("; ", Jar.Where(c => only is null || only.Contains(c.Key)).Select(c => c.Key + "=" + c.Value));
            request.Headers.Remove("Cookie");
            if (cookie.Length > 0) request.Headers.Add("Cookie", cookie);
            var response = await w.Http.SendAsync(request, Ct);
            if (response.Headers.TryGetValues("Set-Cookie", out var all))
                foreach (var line in all)
                {
                    var pair = line.Split(';')[0];
                    var (name, value) = (pair[..pair.IndexOf('=')], pair[(pair.IndexOf('=') + 1)..]);
                    if (value.Length == 0 || line.Contains("max-age=0", StringComparison.OrdinalIgnoreCase)) Jar.Remove(name);
                    else Jar[name] = value;
                }
            return new Shown(response, await response.Content.ReadAsStringAsync(Ct));
        }

        public Task<Shown> GetAsync(string url, params (string Name, string Value)[] headers)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Accept", "text/html");
            request.Headers.Add("Accept-Language", "en");
            foreach (var (name, value) in headers) request.Headers.Add(name, value);
            return SendAsync(request);
        }

        /// <summary>A form of a page this browser was shown: its own origin and, when the page wrote one, the token of the session.</summary>
        public Task<Shown> PostAsync(string url, Shown? from, params (string Name, string Value)[] fields)
        {
            var token = from is null ? null : Regex.Match(from.Body, "name=\"_token\" value=\"([^\"]+)\"") is { Success: true } m ? m.Groups[1].Value : null;
            return SendAsync(w.Kit.Post(url, null, token, fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value)), extra: ("Accept-Language", "en")));
        }

        /// <summary>Follows the app's own steps (the continue door, the question's page) and stops anywhere else.</summary>
        public async Task<Shown> FollowAsync(Shown page)
        {
            for (var i = 0; i < 6 && page.Target is HubPaths.Continue or JoinPage; i++) page = await GetAsync(page.Target!);
            return page;
        }

        /// <summary>The hub signs this person in and sends the browser back.</summary>
        public async Task<Shown> FromHubAsync(Shown began, string sub, string? role = "member", string name = "anna", string sid = "sid-1")
        {
            var url = w.Hub.Authorize(began.Target!, sub, role, name, sid);
            var back = new HttpRequestMessage(HttpMethod.Get, new Uri(url).PathAndQuery);
            return await FollowAsync(await SendAsync(back, only: [FlowCookie]));
        }

        public async Task<Shown> HubAsync(string sub, string? role = "member", string name = "anna", string sid = "sid-1", string? next = null) =>
            await FromHubAsync(await PostAsync(HubPaths.Begin, null, next is null ? [] : [("next", next)]), sub, role, name, sid);

        /// <summary>The press of "Connect" on the question.</summary>
        public Task<Shown> ConnectAsync(Shown question, string? shownAccount = null) =>
            PostAsync(JoinPage, question, ("step", "join"), ("as", shownAccount ?? question.Field("as")));
    }

    private static Task<string> SubOfAsync(World w, Guid user) => w.Db.ScalarAsync<string>("select coalesce(hub_sub, '') from users where id = $1", user);

    private static Task<string> RoleOfAsync(World w, Guid user) => w.Db.ScalarAsync<string>("select roles[1] from users where id = $1", user);

    private static Task<long> LinesAsync(World w, string evt) => w.Db.ScalarAsync<long>("select count(*) from account_audit where event = $1", evt);

    private static async Task<HttpStatusCode> PeopleAsync(Tab browser) => (await browser.GetAsync("/people")).Status;

    // ---- the join ----

    [Fact]
    public async Task A_session_in_the_browser_and_a_sign_in_at_the_hub_ask_one_question_and_one_press_joins()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);

        var question = await browser.HubAsync("sub-owner", "admin", "owen");
        Assert.True(question.IsQuestion, question.Body);
        var text = StartAppKit.Plain(question.Body);
        Assert.Contains("owen", text);
        Assert.Contains("root", text);
        Assert.Contains("Test Hub", text);
        // nothing is joined and nobody is made by looking
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));

        var done = await browser.ConnectAsync(question);
        Assert.Equal(HttpStatusCode.SeeOther, done.Status);
        Assert.Equal("/", done.Target);
        Assert.Equal("sub-owner", await SubOfAsync(w, w.Admin.Who.Id));
        Assert.Equal(1, await w.CountAsync("select count(*) from users where hub_linked and not outside"));
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));
        Assert.Equal(1, await w.CountAsync("select count(*) from sessions where hub_sid = 'sid-1' and hub_hint is not null"));
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins"));
        Assert.DoesNotContain(JoinCookie, browser.Jar.Keys);
        Assert.Equal(1, await LinesAsync(w, "hub.linked"));
        Assert.Equal(HttpStatusCode.OK, await PeopleAsync(browser));

        // the next sign-in through the hub finds the account at once
        var again = await new Tab(w).HubAsync("sub-owner", "admin", "owen", "sid-2");
        Assert.Equal("/", again.Target);
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));
    }

    [Fact]
    public async Task The_same_name_never_joins_and_no_address_names_an_account()
    {
        await using var w = await World.CreateAsync();
        var anna = await w.Kit.AddRealPersonAsync("anna", "member");
        var stranger = new Tab(w);
        // the hub's person is called like the local account: a second person, never the account
        var done = await stranger.HubAsync("sub-anna", "member", "anna");
        Assert.True(stranger.SignedIn);
        Assert.Equal("", await SubOfAsync(w, anna.Who.Id));
        Assert.Equal(1, await w.CountAsync("select count(*) from users where hub_sub = 'sub-anna' and name = 'anna-2' and not hub_linked"));
        Assert.Equal("/", done.Target);

        // no parameter of an address names the account to join: without a proof there is nothing to press
        var asking = await World.CreateAsync(asksFirst: true);
        await using (asking)
        {
            var other = new Tab(asking);
            var choice = await other.HubAsync("sub-x", "member", "root");
            Assert.True(choice.IsChoice, choice.Body);
            var id = asking.Admin.Who.Id.ToString("D");
            foreach (var url in new[] { $"{JoinPage}?as={id}&account={id}&user={id}", $"{HubPaths.Continue}?as={id}&account={id}&user=root" })
                Assert.False((await other.FollowAsync(await other.GetAsync(url))).IsQuestion);
            var press = await other.PostAsync(JoinPage, choice, ("step", "join"), ("as", id));
            Assert.False(other.SignedIn);
            Assert.NotEqual(HttpStatusCode.SeeOther, press.Status);
            Assert.Equal("", await SubOfAsync(asking, asking.Admin.Who.Id));
        }
    }

    [Fact]
    public async Task A_joined_account_keeps_its_role_the_hub_only_decides_whether_it_may_come_in()
    {
        var hooks = new Hooks();
        await using var w = await World.CreateAsync(services: b => b.Services.AddSingleton<IPersonChanged>(hooks));
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");

        // the owner is only a member at the hub: still administrator here
        var owner = new Tab(w).With(w.Admin.Who);
        await owner.ConnectAsync(await owner.HubAsync("sub-owner", "member", "owen"));
        Assert.Equal("admin", await RoleOfAsync(w, w.Admin.Who.Id));
        Assert.Equal(HttpStatusCode.OK, await PeopleAsync(owner));

        // an administrator at the hub does not raise a member here
        var member = new Tab(w).With(mia.Who);
        await member.ConnectAsync(await member.HubAsync("sub-mia", "admin", "mia", "sid-2"));
        Assert.Equal("member", await RoleOfAsync(w, mia.Who.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await PeopleAsync(member));

        // at the next sign-in too: neither the role nor the name follows the hub
        var later = new Tab(w);
        await later.HubAsync("sub-mia", "admin", "renamed-at-the-hub", "sid-3");
        Assert.True(later.SignedIn);
        Assert.Equal("member", await RoleOfAsync(w, mia.Who.Id));
        Assert.Equal("mia", await w.Db.ScalarAsync<string>("select name from users where id = $1", mia.Who.Id));
        Assert.Empty(hooks.Changed);

        // a role this app does not know is no access, also for a joined account
        var none = new Tab(w);
        var refused = await none.HubAsync("sub-mia", "superuser", "mia", "sid-4");
        Assert.Equal("/sign-in?hub_error=hub.no_access", refused.Target);
        Assert.False(none.SignedIn);
    }

    [Fact]
    public async Task An_unknown_role_never_reaches_the_question()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);
        var refused = await browser.HubAsync("sub-owner", "superuser");
        Assert.Equal("/sign-in?hub_error=hub.no_access", refused.Target);
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins"));
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
    }

    [Fact]
    public async Task The_password_still_signs_in_after_joining_and_the_hub_logout_ends_only_the_sessions_of_the_hub()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);
        await browser.ConnectAsync(await browser.HubAsync("sub-owner", "admin", "owen"));
        var viaHub = browser.Jar[StartAppKit.Cookie];

        var (signedIn, _) = await w.Kit.SignInAsync("root", TestAccounts.Password, w.Kit.Accounts.Code(w.Admin.Secret));
        var viaPassword = StartAppKit.SetCookie(signedIn, StartAppKit.Cookie).Value;
        Assert.NotNull(viaPassword);
        Assert.True(await w.AliveAsync(viaPassword));

        Assert.Equal(HttpStatusCode.OK, (await w.BackChannelAsync(w.Hub.LogoutToken("sid-1", "sub-owner"))).StatusCode);
        Assert.False(await w.AliveAsync(viaHub));
        Assert.True(await w.AliveAsync(viaPassword));
    }

    [Fact]
    public async Task A_blocked_account_is_not_joined_and_stays_blocked()
    {
        var host = new HostSessions();
        await using var w = await World.CreateAsync(services: b => b.Services.AddSingleton<IHubJoinProof>(host));
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w).With(mia.Who);
        var question = await browser.HubAsync("sub-mia", "member", "mia");
        Assert.True(question.IsQuestion);

        // blocked between the question and the press; the host still names the account, so the press itself has to refuse it
        host.People["old"] = mia.Who.Id;
        browser.Jar[HostSessions.Cookie] = "old";
        await w.Db.ExecAsync("update users set state = 'blocked' where id = $1", mia.Who.Id);
        var press = await browser.ConnectAsync(question);
        Assert.NotEqual(HttpStatusCode.SeeOther, press.Status);
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));

        // a host that still knows a session of the blocked account: refused, and no open twin is made
        var other = new Tab(w);
        other.Jar[HostSessions.Cookie] = "old";
        var refused = await other.HubAsync("sub-mia", "member", "mia", "sid-2");
        Assert.Equal("/sign-in?hub_error=hub.no_access", refused.Target);
        Assert.False(other.SignedIn);
        Assert.Equal(2, await w.CountAsync("select count(*) from users"));
        Assert.True(await LinesAsync(w, "hub.refused") >= 1);

        // a joined account that is blocked later gets no session from the hub
        await w.Db.ExecAsync("update users set state = 'active', hub_sub = 'sub-mia', hub_linked = true where id = $1", mia.Who.Id);
        await w.Db.ExecAsync("update users set state = 'blocked' where id = $1", mia.Who.Id);
        var blocked = new Tab(w);
        Assert.Equal("/sign-in?hub_error=hub.no_access", (await blocked.HubAsync("sub-mia", "member", "mia", "sid-3")).Target);
        Assert.False(blocked.SignedIn);
    }

    [Fact]
    public async Task The_waiting_row_is_used_once_runs_out_and_belongs_to_one_browser_and_one_person()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");

        // once: the cookie and the page again after the press do nothing
        var browser = new Tab(w).With(mia.Who);
        var question = await browser.HubAsync("sub-mia", "member", "mia");
        var kept = browser.Jar[JoinCookie];
        await browser.ConnectAsync(question);
        await w.Db.ExecAsync("update users set hub_sub = null, hub_linked = false where id = $1", mia.Who.Id);
        var device = await w.Kit.AddDeviceAsync(mia.Who.Id);
        var replay = new Tab(w).With(device);
        replay.Jar[JoinCookie] = kept;
        await replay.PostAsync(JoinPage, null, ("step", "join"), ("as", mia.Who.Id.ToString("D")), ("_token", device.FormToken));
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));

        // ran out
        var late = new Tab(w).With(w.Admin.Who);
        var old = await late.HubAsync("sub-owner", "admin", "owen", "sid-2");
        await w.Db.ExecAsync("update hub_joins set expires_at = now() - interval '1 minute'");
        await late.ConnectAsync(old);
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));

        // another browser, with the same account signed in: without the cookie there is nothing to press
        var first = new Tab(w).With(w.Admin.Who);
        var shown = await first.HubAsync("sub-owner", "admin", "owen", "sid-3");
        var second = new Tab(w).With(w.Admin.Who);
        await second.PostAsync(JoinPage, shown, ("step", "join"), ("as", w.Admin.Who.Id.ToString("D")));
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));

        // another person in the same browser than the question named
        var token = await w.Kit.AddDeviceAsync(mia.Who.Id);
        first.Jar[StartAppKit.Cookie] = token.Token;
        await first.PostAsync(JoinPage, null, ("step", "join"), ("as", w.Admin.Who.Id.ToString("D")), ("_token", token.FormToken));
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));
        Assert.Equal(1, await w.CountAsync("select count(*) from users where state = 'active' and name = 'mia'"));
    }

    [Fact]
    public async Task A_hub_account_that_is_taken_and_an_account_that_is_joined_are_refused()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");

        // the hub's id is taken between the question and the press (another account, or a twin made elsewhere)
        var browser = new Tab(w).With(mia.Who);
        var question = await browser.HubAsync("sub-a", "member", "a");
        await w.Db.ExecAsync("update users set hub_sub = 'sub-a', hub_linked = true where id = $1", w.Admin.Who.Id);
        var press = await browser.ConnectAsync(question);
        Assert.NotEqual(HttpStatusCode.SeeOther, press.Status);
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));

        // the account is joined between the question and the press
        var next = new Tab(w).With(mia.Who);
        var again = await next.HubAsync("sub-b", "member", "b", "sid-2");
        await w.Db.ExecAsync("update users set hub_sub = 'sub-c', hub_linked = true where id = $1", mia.Who.Id);
        await next.ConnectAsync(again);
        Assert.Equal("sub-c", await SubOfAsync(w, mia.Who.Id));
        Assert.Equal(0, await w.CountAsync("select count(*) from users where hub_sub = 'sub-b'"));
    }

    [Fact]
    public async Task Two_accounts_pressing_for_one_hub_account_at_the_same_moment_leave_one()
    {
        await using var w = await World.CreateAsync();
        for (var round = 0; round < 4; round++)
        {
            var sub = "sub-" + round;
            var a = await w.Kit.AddRealPersonAsync("a" + round, "member");
            var b = await w.Kit.AddRealPersonAsync("b" + round, "member");
            var first = new Tab(w).With(a.Who);
            var second = new Tab(w).With(b.Who);
            var one = await first.HubAsync(sub, "member", "x", "sid-a" + round);
            var two = await second.HubAsync(sub, "member", "x", "sid-b" + round);
            Assert.True(one.IsQuestion && two.IsQuestion);
            var done = await Task.WhenAll(first.ConnectAsync(one), second.ConnectAsync(two));
            Assert.Single(done, d => d.Status == HttpStatusCode.SeeOther);
            Assert.DoesNotContain(done, d => d.Status == HttpStatusCode.InternalServerError);
            Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from users where hub_sub = $1", sub));
            Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from sessions where hub_sid in ($1, $2)", "sid-a" + round, "sid-b" + round));
        }
    }

    [Fact]
    public async Task Another_account_signs_out_asks_for_the_other_and_the_question_names_that_one()
    {
        var host = new HostSessions();
        await using var w = await World.CreateAsync(services: b => b.Services.AddSingleton<IHubJoinProof>(host));
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w).With(w.Admin.Who);
        browser.Jar[HostSessions.Cookie] = "old";
        host.People["old"] = w.Admin.Who.Id;
        var question = await browser.HubAsync("sub-mia", "member", "mia");

        var other = await browser.PostAsync(JoinPage, question, ("step", "other"));
        Assert.Equal("/sign-in?next=%2Fapi%2Fauth%2Fhub%2Fcontinue&local=1", other.Target);
        Assert.False(browser.SignedIn);
        Assert.False(await w.AliveAsync(w.Admin.Who.Token));

        var asked = await SignInAsync(w, browser, "mia", mia.Secret, HubPaths.Continue);
        Assert.True(asked.IsQuestion, asked.Body);
        Assert.Equal(mia.Who.Id.ToString("D"), asked.Field("as"));
        await browser.ConnectAsync(asked);
        Assert.Equal("sub-mia", await SubOfAsync(w, mia.Who.Id));
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
    }

    /// <summary>The app's own sign-in in this browser, both steps, on to <paramref name="next"/>.</summary>
    private static async Task<Shown> SignInAsync(World w, Tab browser, string user, string secret, string next)
    {
        var first = await browser.PostAsync("/sign-in", null, ("user", user), ("password", TestAccounts.Password), ("next", next));
        var code = await browser.PostAsync("/sign-in/code", null, ("code", w.Kit.Accounts.Code(secret)), ("next", next));
        Assert.Equal(HttpStatusCode.SeeOther, first.Status);
        return await browser.FollowAsync(code);
    }

    // ---- an app that asks first ----

    [Fact]
    public async Task An_app_that_asks_first_makes_nobody_before_the_answer_and_new_makes_the_person_with_the_apps_rows()
    {
        var hooks = new Hooks();
        await using var w = await World.CreateAsync(asksFirst: true, services: b => b.Services.AddSingleton<IRegistrationHook>(hooks).AddSingleton<IPersonChanged>(hooks));
        var browser = new Tab(w);
        var choice = await browser.HubAsync("sub-new", "member", "nina", next: "/items");
        Assert.True(choice.IsChoice, choice.Body);
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));
        Assert.False(browser.SignedIn);

        var done = await browser.PostAsync(JoinPage, choice, ("step", "new"));
        Assert.Equal("/items", done.Target);
        Assert.True(browser.SignedIn);
        var joined = Assert.Single(hooks.Joined);
        Assert.Equal((JoinKind.Hub, "nina", "member"), (joined.Kind, joined.Name, joined.Role));
        Assert.Equal(1, await w.CountAsync("select count(*) from user_settings where key = 'test.hook'"));
        Assert.Equal(1, await LinesAsync(w, "hub.created"));

        // the hub gives another role: the app is told, after the change
        await new Tab(w).HubAsync("sub-new", "viewer", "nina", "sid-2");
        var change = Assert.Single(hooks.Changed);
        Assert.Equal((joined.UserId, PersonChangeKind.RoleChanged, "member", "viewer"), (change.PersonId, change.Kind, change.OldRole, change.NewRole));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_hook_that_refuses_or_fails_leaves_no_person(bool fails)
    {
        var hooks = new Hooks { Refuse = !fails, Throw = fails };
        await using var w = await World.CreateAsync(services: b => b.Services.AddSingleton<IRegistrationHook>(hooks));
        var browser = new Tab(w);
        var done = await browser.HubAsync("sub-new", "member", "nina");
        if (fails) Assert.Equal(HttpStatusCode.InternalServerError, done.Status);
        else Assert.Equal("/sign-in?hub_error=hub.failed", done.Target);
        Assert.False(browser.SignedIn);
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));
        Assert.Equal(0, await w.CountAsync("select count(*) from user_settings where key = 'test.hook'"));
        Assert.Equal(0, await w.CountAsync("select count(*) from sessions where hub_sid is not null"));
    }

    [Fact]
    public async Task I_have_an_account_leads_to_the_apps_own_sign_in_and_then_the_question()
    {
        await using var w = await World.CreateAsync(asksFirst: true);
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w);
        var choice = await browser.HubAsync("sub-mia", "member", "mia");
        var form = await browser.FollowAsync(await browser.PostAsync(JoinPage, choice, ("step", "have")));
        Assert.Equal("/sign-in?next=%2Fapi%2Fauth%2Fhub%2Fcontinue&local=1", form.Target);

        var question = await SignInAsync(w, browser, "mia", mia.Secret, HubPaths.Continue);
        Assert.True(question.IsQuestion, question.Body);
        await browser.ConnectAsync(question);
        Assert.Equal("sub-mia", await SubOfAsync(w, mia.Who.Id));
        Assert.Equal(2, await w.CountAsync("select count(*) from users"));
    }

    [Fact]
    public async Task With_a_proof_nobody_new_is_made_and_the_host_s_older_session_joins_an_imported_account()
    {
        var host = new HostSessions();
        await using var w = await World.CreateAsync(asksFirst: true, services: b => b.Services.AddSingleton<IHubJoinProof>(host));
        await w.Kit.Accounts.Import.ImportAsync("olga", TestAccounts.LegacyHash("old password of olga"), "member", blocked: false, Ct);
        var olga = await w.Db.ScalarAsync<Guid>("select id from users where name = 'olga'");
        host.People["old"] = olga;
        var browser = new Tab(w);
        browser.Jar[HostSessions.Cookie] = "old";

        var question = await browser.HubAsync("sub-olga", "member", "olga");
        Assert.True(question.IsQuestion, question.Body);
        // "start new" is not an answer while a proof names an account
        await browser.PostAsync(JoinPage, question, ("step", "new"));
        Assert.Equal(2, await w.CountAsync("select count(*) from users"));

        var asked = await browser.FollowAsync(await browser.GetAsync(HubPaths.Continue));
        await browser.ConnectAsync(asked);
        Assert.Equal("sub-olga", await SubOfAsync(w, olga));
        // she has no second factor of her own yet: the session of the hub counts
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/account")).Status);

        // an import that runs out drops the old hash and leaves the joined account as it is
        await w.Kit.App.Services.GetRequiredService<UserStore>().ExpireImportsAsync(DateTimeOffset.UtcNow.AddDays(1), Ct);
        Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from users where id = $1 and state = 'active' and password_hash = '' and not imported and hub_linked", olga));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/account")).Status);
    }

    // ---- silent and framed ----

    private static readonly (string, string)[] Visit = [("Sec-Fetch-Dest", "document"), ("Sec-Fetch-Mode", "navigate")];
    private static readonly (string, string)[] InFrame = [("Sec-Fetch-Dest", "iframe"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Site", "same-site")];

    [Fact]
    public async Task The_silent_sign_in_reaches_the_question_and_never_loops()
    {
        await using var w = await World.CreateAsync(asksFirst: true);
        var browser = new Tab(w);
        var silent = await browser.GetAsync("/sign-in", Visit);
        Assert.Contains("prompt=none", silent.Target);
        var choice = await browser.FromHubAsync(silent, "sub-new", "member", "nina");
        Assert.True(choice.IsChoice, choice.Body);

        // while the row waits the sign-in page stays, also when the guard of the silent try has run out
        browser.Jar.Remove("startapp_hubsilent");
        var page = await browser.GetAsync("/sign-in", Visit);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Null(page.Target);

        // a row that ran out ends at the sign-in page with its words, not at the hub
        await w.Db.ExecAsync("update hub_joins set expires_at = now() - interval '1 minute'");
        var gone = await browser.FollowAsync(await browser.GetAsync(JoinPage));
        Assert.Equal("/sign-in?hub_error=hub.state", gone.Target);
        Assert.DoesNotContain(JoinCookie, browser.Jar.Keys);
    }

    [Fact]
    public async Task The_window_a_frame_opened_reaches_the_question_keeps_its_opener_and_hands_the_session_back()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);                  // the window is top level: the older session is there
        var began = await browser.PostAsync(HubPaths.Begin, null, ("next", WindowPath));
        var question = await browser.FromHubAsync(began, "sub-owner", "admin", "owen");
        Assert.True(question.IsQuestion, question.Body);
        Assert.Equal("unsafe-none", question.Opener);

        var done = await browser.ConnectAsync(question);
        Assert.Equal(WindowPath, done.Target);
        Assert.Equal("unsafe-none", done.Opener);
        var window = await browser.GetAsync(done.Target!);
        Assert.Contains("data-code=\"", window.Body);
    }

    [Fact]
    public async Task In_a_frame_without_the_older_session_nobody_is_made_and_the_window_asks_and_gives_the_frame_its_session()
    {
        var host = new HostSessions();
        await using var w = await World.CreateAsync(asksFirst: true, services: b => b.Services.AddSingleton<IHubJoinProof>(host));
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        host.People["old"] = mia.Who.Id;

        // the frame: a silent sign-in, no older session
        var frame = new Tab(w);
        var silent = await frame.GetAsync("/sign-in", InFrame);
        Assert.Contains("prompt=none", silent.Target);
        await frame.FromHubAsync(silent, "sub-mia", "member", "mia");
        var choice = await frame.GetAsync(JoinPage, InFrame);
        Assert.True(choice.IsChoice, choice.Body);
        Assert.Contains("<b-hubframe>", choice.Body);
        Assert.Equal(2, await w.CountAsync("select count(*) from users"));
        var code = choice.Field("code");
        Assert.DoesNotContain("sub-mia", choice.Body);

        // the window: the same browser's cookie of the row, and there the older session too
        var window = new Tab(w);
        window.Jar[HostSessions.Cookie] = "old";
        // without the cookie of the row the code is worth nothing
        await window.PostAsync(JoinPage, choice, ("step", "window"), ("code", code), ("next", WindowPath));
        Assert.Equal(1, await w.CountAsync("select count(*) from hub_joins where window_hash is not null"));
        window.Jar[JoinCookie] = frame.Jar[JoinCookie];
        var posted = await window.PostAsync(JoinPage, choice, ("step", "window"), ("code", code), ("next", WindowPath));
        Assert.Equal("unsafe-none", posted.Opener);
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins where window_hash is not null"));
        var question = await window.FollowAsync(posted);
        Assert.True(question.IsQuestion, question.Body);
        Assert.Equal("unsafe-none", question.Opener);
        var done = await window.ConnectAsync(question);
        Assert.Equal(WindowPath, done.Target);
        var end = await window.GetAsync(done.Target!);
        var handover = Regex.Match(end.Body, "data-code=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(handover);

        // the frame trades the code for its own session (decision 759)
        var traded = await frame.PostAsync("/sign-in/frame", null, ("code", handover), ("next", "/"));
        Assert.Equal(HttpStatusCode.SeeOther, traded.Status);
        Assert.Contains("startapp_fsid", frame.Jar.Keys);
        Assert.Equal("sub-mia", await SubOfAsync(w, mia.Who.Id));
    }

    [Fact]
    public async Task The_code_for_the_window_works_once_and_a_wrong_one_not_at_all()
    {
        await using var w = await World.CreateAsync(asksFirst: true);
        var browser = new Tab(w);
        await browser.HubAsync("sub-new", "member", "nina");
        var choice = await browser.GetAsync(JoinPage, InFrame);
        var code = choice.Field("code");

        await browser.PostAsync(JoinPage, choice, ("step", "window"), ("code", "wrong-code"), ("next", WindowPath));
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins where have_account"));
        var posted = await browser.PostAsync(JoinPage, choice, ("step", "window"), ("code", code), ("next", WindowPath));
        Assert.Equal(1, await w.CountAsync("select count(*) from hub_joins where have_account and back = '/sign-in/window?frame=1&next=%2F'"));
        // the app's own sign-in in that window keeps the opener too, or the frame never gets its session
        var signIn = await browser.FollowAsync(posted);
        Assert.Equal("unsafe-none", (await browser.GetAsync(signIn.Target!)).Opener);
        await w.Db.ExecAsync("update hub_joins set have_account = false");
        await browser.PostAsync(JoinPage, choice, ("step", "window"), ("code", code), ("next", WindowPath));
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins where have_account"));
    }

    // ---- from the person's settings ----

    /// <summary>"Connect" on the account page: the question of the page, the press, and the way to the hub.</summary>
    private static async Task<Shown> PressConnectAsync(Tab browser)
    {
        var asked = await browser.GetAsync("/account/hub");
        Assert.Contains("value=\"link\"", asked.Body);
        return await browser.PostAsync("/account/hub", asked, ("do", "link"));
    }

    [Fact]
    public async Task In_a_frame_of_the_desk_connect_runs_in_a_window_that_comes_back()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w).With(mia.Who);
        var framed = await browser.GetAsync("/account/hub", InFrame);
        Assert.Contains("<b-hubwindow data-framed=\"1\"", framed.Body);
        Assert.DoesNotContain("target=\"_blank\"", framed.Body.Split("<main")[1]);
        await browser.PostAsync("/account/hub", framed, ("do", "link"), ("next", "/sign-in/window?next=%2Faccount"));
        Assert.Equal(1, await w.CountAsync("select count(*) from hub_flows where back = '/sign-in/window?next=%2Faccount'"));
    }

    [Fact]
    public async Task Connect_from_the_settings_joins_the_own_account_and_disconnect_needs_another_way_in()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w).With(mia.Who);
        Assert.Contains("href=\"/account/hub\"", (await browser.GetAsync("/account")).Body);

        var question = await browser.FromHubAsync(await PressConnectAsync(browser), "sub-mia", "member", "mimi");
        Assert.True(question.IsQuestion, question.Body);
        await browser.ConnectAsync(question);
        Assert.Equal("sub-mia", await SubOfAsync(w, mia.Who.Id));
        var account = StartAppKit.Plain((await browser.GetAsync("/account")).Body);
        Assert.Contains("Signs in with Test Hub", account);

        // without a password (and no passkey that works here) the hub is the only way in: it stays
        await w.Db.ExecAsync("update users set password_hash = '' where id = $1", mia.Who.Id);
        var dialog = await browser.GetAsync("/account/hub");
        var refused = await browser.PostAsync("/account/hub", dialog, ("do", "unlink"));
        Assert.Contains("Nothing else would sign you in", StartAppKit.Plain(refused.Body));
        Assert.Equal("sub-mia", await SubOfAsync(w, mia.Who.Id));

        // with a password it goes, and with it the sessions made through the hub, only those
        await w.Db.ExecAsync("update users set password_hash = 'x' where id = $1", mia.Who.Id);
        var own = await w.Kit.AddDeviceAsync(mia.Who.Id);
        var done = await browser.PostAsync("/account/hub", dialog, ("do", "unlink"));
        Assert.Equal("/sign-in", done.Target);
        Assert.False(browser.SignedIn);
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));
        Assert.Equal(0, await w.CountAsync("select count(*) from users where hub_linked"));
        Assert.Equal(0, await w.CountAsync("select count(*) from sessions where hub_sid is not null"));
        Assert.True(await w.AliveAsync(own.Token));
        Assert.Equal(1, await LinesAsync(w, "hub.unlinked"));
    }

    [Fact]
    public async Task Connect_refuses_a_hub_account_of_somebody_else_and_an_answer_for_another_session()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        // the twin: this hub id already belongs to a person of its own
        await new Tab(w).HubAsync("sub-mia", "member", "twin");
        var browser = new Tab(w).With(mia.Who);
        var refused = await browser.FromHubAsync(await PressConnectAsync(browser), "sub-mia", "member", "twin");
        Assert.Equal("/account/hub?hub_error=hub.taken", refused.Target);
        Assert.Equal(mia.Who.Token, browser.Jar[StartAppKit.Cookie]);       // never signed in as the other person
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));

        // mia began it, the administrator's session is in the browser when the hub answers: not theirs to press
        var began = await PressConnectAsync(browser);
        browser.With(w.Admin.Who);
        var other = await browser.FromHubAsync(began, "sub-new", "admin", "owen");
        Assert.False(other.IsQuestion);
        Assert.Equal("/account/hub?hub_error=hub.state", other.Target);
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
        Assert.Equal("", await SubOfAsync(w, mia.Who.Id));

        // a press on the page of another origin, or without the session's token, starts nothing
        var foreign = await browser.SendAsync(w.Kit.Post("/account/hub", null, w.Admin.Who.FormToken, [new("do", "link")], origin: "https://evil.example"));
        Assert.Equal(HttpStatusCode.Forbidden, foreign.Status);
        var tokenless = await browser.PostAsync("/account/hub", null, ("do", "link"));
        Assert.Equal(HttpStatusCode.Forbidden, tokenless.Status);
    }

    // ---- what the review found ----

    /// <summary>A joined account as the join leaves it: the hub's id and the address of the hub it was joined at.</summary>
    private static Task<int> LinkAsync(World w, Guid user, string sub) => w.Db.ExecAsync("update users set hub_sub = $2, hub_linked = true, hub_issuer = $3 where id = $1", user, sub, w.Hub.Url);

    private static async Task JoinOwnerAsync(World w, Tab browser) => await browser.ConnectAsync(await browser.HubAsync("sub-owner", "admin", "mimi"));

    [Theory]
    [InlineData("sid-9", "sub-new")]
    [InlineData("sid-9", null)]
    [InlineData(null, "sub-new")]
    public async Task The_hub_s_sign_out_ends_a_sign_in_that_waits(string? sid, string? sub)
    {
        await using var w = await World.CreateAsync(asksFirst: true);
        var browser = new Tab(w);
        var choice = await browser.HubAsync("sub-new", "member", "nina", "sid-9");
        Assert.True(choice.IsChoice, choice.Body);

        Assert.Equal(HttpStatusCode.OK, (await w.BackChannelAsync(w.Hub.LogoutToken(sid, sub))).StatusCode);
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins"));
        await browser.PostAsync(JoinPage, choice, ("step", "new"));
        Assert.False(browser.SignedIn);
        Assert.Equal(1, await w.CountAsync("select count(*) from users"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sign_out_of_the_app_ends_the_sign_in_that_waits_in_that_browser(bool asADevice)
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);
        var question = await browser.HubAsync("sub-owner", "admin", "mimi");
        Assert.True(question.IsQuestion, question.Body);

        if (asADevice)
        {
            var end = $"/account/devices/{await w.Db.ScalarAsync<Guid>("select id from sessions where user_id = $1", w.Admin.Who.Id)}/end";
            await browser.PostAsync(end, await browser.GetAsync(end));
        }
        else await browser.PostAsync("/sign-out", question);
        Assert.False(browser.SignedIn);
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins"));
        Assert.DoesNotContain(JoinCookie, browser.Jar.Keys);
    }

    [Fact]
    public async Task A_session_the_hub_made_sets_up_no_passkey_for_a_joined_account()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);
        await JoinOwnerAsync(w, browser);
        w.Kit.App.Services.GetRequiredService<PasskeySite>().Apply("\"http://localhost:8080\"");
        var passkeys = w.Kit.App.Services.GetRequiredService<PasskeyService>();
        var id = w.Admin.Who.Id;

        var viaHub = new SessionIdentity(id, "root", ["admin"], "", null, await w.Db.ScalarAsync<Guid>("select id from sessions where hub_sid = 'sid-1'"), "sid-1");
        Assert.Equal("passkey.local_only", (await passkeys.BeginRegistrationAsync(viaHub, TestAccounts.Ip, Ct)).Error?.Code);
        Assert.Equal("passkey.local_only", (await passkeys.FinishRegistrationAsync(viaHub, new PasskeyAnswer("{}", "key"), TestAccounts.Ip, Ct)).Error?.Code);
        var page = await browser.GetAsync("/account");
        Assert.Contains("id=\"passkeys\"", page.Body);
        Assert.DoesNotContain("data-mode=\"add\"", page.Body);

        // the same account in a session of its own may
        var own = await w.Kit.AddDeviceAsync(id);
        var mine = new SessionIdentity(id, "root", ["admin"], "", null, await w.Db.ScalarAsync<Guid>("select id from sessions where hash = $1", SessionTokens.Hash(own.Token)), null);
        Assert.True((await passkeys.BeginRegistrationAsync(mine, TestAccounts.Ip, Ct)).Ok);
        Assert.Contains("data-mode=\"add\"", (await new Tab(w).With(own).GetAsync("/account")).Body);
    }

    [Fact]
    public async Task The_person_sees_whose_hub_account_is_joined_and_that_a_password_change_keeps_it()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var before = await new Tab(w).With(mia.Who).GetAsync("/account/password");
        Assert.DoesNotContain("stays connected", StartAppKit.Plain(before.Body));

        var browser = new Tab(w).With(w.Admin.Who);
        await JoinOwnerAsync(w, browser);
        Assert.Equal("mimi", await w.Db.ScalarAsync<string>("select detail from account_audit where event = 'hub.linked'"));
        Assert.Contains("Connected account: mimi", StartAppKit.Plain((await browser.GetAsync("/account")).Body));
        Assert.Contains("Connected account: mimi", StartAppKit.Plain((await browser.GetAsync("/account/hub")).Body));

        var own = new Tab(w).With(await w.Kit.AddDeviceAsync(w.Admin.Who.Id));
        var password = await own.GetAsync("/account/password");
        Assert.Contains("stays connected", StartAppKit.Plain(password.Body));
        Assert.Contains("href=\"/account/hub\"", password.Body);

        // the name comes from outside: it is written as text
        await w.Db.ExecAsync("update users set hub_name = '<b>x' where id = $1", w.Admin.Who.Id);
        var account = await own.GetAsync("/account");
        Assert.Contains("&lt;b&gt;x", account.Body);
        Assert.DoesNotContain("<b>x", account.Body);
    }

    [Fact]
    public async Task A_logout_of_the_hub_that_names_only_the_person_leaves_the_sessions_of_the_password()
    {
        await using var w = await World.CreateAsync();
        var browser = new Tab(w).With(w.Admin.Who);
        await JoinOwnerAsync(w, browser);
        var viaHub = browser.Jar[StartAppKit.Cookie];
        var own = await w.Kit.AddDeviceAsync(w.Admin.Who.Id);

        Assert.Equal(HttpStatusCode.OK, (await w.BackChannelAsync(w.Hub.LogoutToken(null, "sub-owner"))).StatusCode);
        Assert.False(await w.AliveAsync(viaHub));
        Assert.True(await w.AliveAsync(own.Token));
    }

    [Fact]
    public async Task A_disconnect_at_the_same_moment_as_a_sign_in_through_the_hub_leaves_no_session_of_the_hub()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        await LinkAsync(w, mia.Who.Id, "sub-mia");
        await using var conn = await w.Db.Data.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        // the disconnect holds the row of the person, as DisconnectAsync does
        await conn.ExecAsync(tx, "select 1 from users where id = $1 for update", Ct, mia.Who.Id);
        var signIn = w.Kit.App.Services.GetRequiredService<HubAccounts>().SignInAsync(new HubIdentity("sub-mia", "sid-1", "mia", "member"), TestAccounts.Ip, "test agent", Ct);
        // wait until the sign-in stands at the row (it read the person before, as joined)
        for (var i = 0; i < 200 && await w.CountAsync("select count(*) from pg_stat_activity where wait_event_type = 'Lock' and (query like '%for share of u%' or query like 'insert into sessions%')") == 0; i++) await Task.Delay(50, Ct);
        Assert.False(signIn.IsCompleted);
        await conn.ExecAsync(tx, "update users set hub_sub = null, hub_linked = false, hub_issuer = null where id = $1", Ct, mia.Who.Id);
        await tx.CommitAsync(Ct);

        Assert.False((await signIn).Ok);
        Assert.Equal(0, await w.CountAsync("select count(*) from sessions where hub_sid is not null"));
    }

    [Fact]
    public async Task A_window_mark_is_left_only_for_a_row_that_is_there()
    {
        await using var w = await World.CreateAsync(asksFirst: true);
        var browser = new Tab(w);
        await browser.HubAsync("sub-new", "member", "nina");
        var choice = await browser.GetAsync(JoinPage, InFrame);
        var code = choice.Field("code");
        await w.Db.ExecAsync("delete from hub_joins");

        var posted = await browser.PostAsync(JoinPage, choice, ("step", "window"), ("code", code), ("next", WindowPath));
        Assert.DoesNotContain(posted.Response.Headers.TryGetValues("Set-Cookie", out var set) ? set : [], c => c.StartsWith("startapp_hubjoinwin=1", StringComparison.Ordinal));

        // a mark that outlived its row opens no sign-in page
        var marked = new Tab(w);
        marked.Jar["startapp_hubjoinwin"] = "1";
        Assert.Equal("same-origin", (await marked.GetAsync("/sign-in")).Opener);
    }

    [Fact]
    public async Task A_joined_account_counts_only_at_the_hub_it_was_joined_at()
    {
        await using var w = await World.CreateAsync();
        var mia = await w.Kit.AddRealPersonAsync("mia", "member");
        var browser = new Tab(w).With(mia.Who);
        await browser.ConnectAsync(await browser.HubAsync("sub-mia", "member", "mia"));
        var owner = new Tab(w).With(w.Admin.Who);
        var waiting = await owner.HubAsync("sub-owner", "admin", "mimi", "sid-2");
        Assert.True(waiting.IsQuestion, waiting.Body);
        var users = w.Kit.App.Services.GetRequiredService<UserStore>();
        var people = w.Kit.App.Services.GetRequiredService<HubPeople>();
        Assert.Equal("sub-mia", await people.SubOfAsync(mia.Who.Id, Ct));

        // the installation is pointed at another hub, which uses the same ids
        await using var first = w.Hub;
        w.Hub = await TestHub.StartAsync();
        await w.ConfigureAsync();

        var stranger = new Tab(w);
        var refused = await stranger.HubAsync("sub-mia", "member", "somebody", "sid-3");
        Assert.Equal("/sign-in?hub_error=hub.taken", refused.Target);
        Assert.False(stranger.SignedIn);
        Assert.Null(await people.SubOfAsync(mia.Who.Id, Ct));
        Assert.DoesNotContain(await people.ActiveAsync(Ct), p => p.UserId == mia.Who.Id);
        Assert.Null(await users.FindByHubSubHereAsync("sub-mia", Ct));

        // the question the first hub's sign-in left behind is nothing any more
        await owner.ConnectAsync(waiting);
        Assert.Equal("", await SubOfAsync(w, w.Admin.Who.Id));
    }
}
