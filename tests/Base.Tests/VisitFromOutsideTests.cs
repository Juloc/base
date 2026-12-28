using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Base.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// A visit from another site (a link in a mail, the start of an installed app from a phone's home screen) carries no <c>SameSite=Strict</c> cookie: it goes once over a page of ours, then the signed-in person is known (decision 1052).
/// Everything that is no plain visit is answered as before, and nobody without a session gets anything but the sign-in page.
/// </summary>
public class VisitFromOutsideTests
{
    private static readonly (string, string)[] Outside = [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "document")];

    private static HttpRequestMessage With(HttpRequestMessage request, params (string Name, string Value)[] headers)
    {
        foreach (var (name, value) in headers) request.Headers.Add(name, value);
        return request;
    }

    private static string GoneOn(string html) => WebUtility.HtmlDecode(Regex.Match(html, "http-equiv=\"refresh\" content=\"0;url=([^\"]*)\"").Groups[1].Value);

    [Theory]
    [InlineData("/", "/?_bounced=2", "")]
    [InlineData("/?q=a%20b%26c&page=2", "/?q=a%20b%26c&page=2&_bounced=2", "?q=a%20b%26c&page=2")]
    [InlineData("/account", "/account?_bounced=2", "")]
    public async Task A_signed_in_person_from_another_site_is_known_after_one_page_of_ours_and_the_page_still_knows_where_the_visit_came_from(string address, string marked, string query)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var seen = new System.Collections.Concurrent.ConcurrentQueue<(string Site, string Query)>();
        await using var kit = await StartAppKit.StartAsync(db, configure: b => b.Services.AddSingleton<IStartupFilter>(new Seen(seen)));
        var person = await kit.AddPersonAsync("Test Person", "member");
        // the browser withholds the cookie
        var first = await kit.Client.SendAsync(With(kit.Get(address), Outside));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("no-store", first.Headers.CacheControl?.ToString());
        Assert.False(first.Headers.Contains("Set-Cookie"));
        var html = await first.Content.ReadAsStringAsync();
        Assert.Equal(marked, GoneOn(html));
        Assert.DoesNotContain("Test Person", html);
        // the page of ours goes on: the cookie comes
        var second = await kit.Client.SendAsync(With(kit.Get(marked, person.Token), ("Sec-Fetch-Site", "same-origin"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "document")));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        // the page and every guard in it: from another site, at the address without the mark
        Assert.Equal(("cross-site", query), seen.Last());
        Assert.DoesNotContain("_bounced", await second.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/account?_BOUNCED=1")]
    [InlineData("/account?_Bounced=2&_bounced=2")]
    [InlineData("/account?%5Fbounced=x")]
    public async Task A_mark_in_any_writing_leads_to_no_loop(string address)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("Test Person", "member");
        Assert.Equal(HttpStatusCode.OK, (await kit.Client.SendAsync(With(kit.Get(address, person.Token), ("Sec-Fetch-Site", "same-origin")))).StatusCode);
        Assert.Equal("/sign-in?next=%2Faccount", (await kit.Client.SendAsync(With(kit.Get(address), Outside))).Headers.Location!.OriginalString);
    }

    // what is left of the request when the page has been made
    private sealed class Seen(System.Collections.Concurrent.ConcurrentQueue<(string, string)> seen) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext c, RequestDelegate go) => { await go(c); seen.Enqueue((c.Request.Headers["Sec-Fetch-Site"].ToString(), c.Request.QueryString.Value ?? "")); });
            next(app);
        };
    }

    [Fact]
    public async Task Without_a_session_there_is_one_bounce_at_most_and_then_the_sign_in()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        // whatever the browser says of the second visit, it is not bounced again
        foreach (var site in new[] { "same-origin", "cross-site" })
        {
            var second = await kit.Client.SendAsync(With(kit.Get("/?q=x&_bounced=1"), ("Sec-Fetch-Site", site), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "document")));
            Assert.Equal(HttpStatusCode.SeeOther, second.StatusCode);
            Assert.Equal("/sign-in?next=%2F%3Fq%3Dx", second.Headers.Location!.OriginalString);
        }
        // a session that ended is none
        var gone = await kit.Client.SendAsync(kit.Get("/?_bounced=1", "not-a-session"));
        Assert.Equal("/sign-in?next=%2F", gone.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Only_a_plain_visit_is_bounced()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var other = new (string Name, (string, string)[] Headers)[]
        {
            ("no word of a browser", []),
            ("a word alone", [("Sec-Fetch-Site", "cross-site")]),
            ("the own site", [("Sec-Fetch-Site", "same-origin"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "document")]),
            ("the address bar", [("Sec-Fetch-Site", "none"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "document")]),
            ("a frame", [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Mode", "navigate"), ("Sec-Fetch-Dest", "iframe")]),
            ("a picture", [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Mode", "no-cors"), ("Sec-Fetch-Dest", "image")]),
            ("a fetch", [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Mode", "cors"), ("Sec-Fetch-Dest", "empty")]),
            ("a speculative load", [.. Outside, ("Sec-Purpose", "prefetch;prerender")]),
        };
        foreach (var (name, headers) in other)
        {
            var answer = await kit.Client.SendAsync(With(kit.Get("/"), headers));
            Assert.True(answer.StatusCode == HttpStatusCode.SeeOther && answer.Headers.Location!.OriginalString == "/sign-in?next=%2F", name + ": " + (int)answer.StatusCode);
        }
        // a form of another site is refused before anything is looked at, with and without the session, and never sent on
        var person = await kit.AddPersonAsync("Test Person", "member");
        foreach (var who in new[] { null, person })
        {
            var post = await kit.Client.SendAsync(kit.Post("/items/new", who, who?.FormToken, StartAppKit.Item("x"), origin: "https://evil.example", extra: Outside));
            Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
            Assert.Equal("", GoneOn(await post.Content.ReadAsStringAsync()));
        }
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from sk_items"));
        // the page of ours leads to a path of this server, whatever the address looks like
        var odd = await kit.Client.SendAsync(With(kit.Get("/?u=https://evil.example/&_x=//evil.example"), Outside));
        Assert.StartsWith("/?u=", GoneOn(await odd.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task The_sign_in_form_of_a_person_who_has_a_session_after_all_goes_on_and_uses_nothing_of_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("Test Person", "member");
        var before = await db.ScalarAsync<long>("select count(*) from sessions");
        async Task<HttpResponseMessage> Send(string? next, string origin = "default") => await kit.Client.SendAsync(kit.Post("/sign-in", person, null,
            [new("user", "somebody"), new("password", "wrong horse battery staple"), .. next is null ? Array.Empty<KeyValuePair<string, string>>() : [new("next", next)]], origin: origin));
        foreach (var (next, to) in new[] { (null, "/"), ("/account", "/account"), ("https://evil.example/", "/"), ("//evil.example", "/") })
        {
            var answer = await Send(next);
            Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
            Assert.Equal(to, answer.Headers.Location!.OriginalString);
            // told that there was a session already; no session cookie is written
            Assert.DoesNotContain(answer.Headers.GetValues("Set-Cookie"), c => c.StartsWith(StartAppKit.Cookie + "=", StringComparison.Ordinal));
        }
        Assert.Equal(before, await db.ScalarAsync<long>("select count(*) from sessions"));
        // a form of another site is refused as before
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/account", "https://evil.example")).StatusCode);
        // every other form of a signed-in person still needs its token
        Assert.Equal(HttpStatusCode.Forbidden, (await kit.Client.SendAsync(kit.Post("/items/new", person, null, StartAppKit.Item("x")))).StatusCode);
    }
}

// the same in a real browser: the start page of "another site" is the app under the machine's number, which is another site than its name
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task A_start_from_outside_finds_the_signed_in_person_and_without_a_session_it_ends_at_the_sign_in()
    {
        var log = new System.Collections.Concurrent.ConcurrentQueue<Visit>();
        await using var page = await Page.OpenAsync(configure: b => b.Services.AddSingleton<IStartupFilter>(new Visits(log)));
        await page.StrictAsync();
        foreach (var address in new[] { "/", "/account?x=a%20b" })
        {
            log.Clear();
            await page.FromOutsideAsync(address);
            await page.UntilAsync($"location.pathname + location.search === '{address}' && document.querySelector('.shell-main')");
            // what the browser really did: no cookie from outside, the cookie after our page, and no more than that
            var path = address.Split('?')[0];
            Assert.Equal([("cross-site", false), ("same-origin", true)], log.Where(v => v.Path == path).Select(v => (v.Site, v.Cookie)));
            Assert.DoesNotContain(log, v => v.Path == "/sign-in");
        }
        // reloading and going back do not meet the page between
        // the mark goes with the old page: without it the wait would end on the page that is about to be left, and the request of the reload would be counted below
        await page.RunAsync("window.before = 1; location.reload()");
        await page.UntilAsync("window.before === undefined && location.pathname === '/account' && document.querySelector('.shell-main')");

        // without a session: the sign-in, once, with the way back
        await page.SignOutAsync();
        log.Clear();
        await page.FromOutsideAsync("/account");
        await page.UntilAsync("location.pathname === '/sign-in' && document.querySelector('form.auth-form')");
        Assert.Equal("?next=%2Faccount", await page.TextAsync("location.search"));
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.Equal(2, log.Count(v => v.Path == "/account"));
        Assert.Equal(1, log.Count(v => v.Path == "/sign-in"));

        // the form that was drawn without the cookie, sent by a browser that has one: it goes on instead of "refused"
        await page.StrictAsync();
        await page.RunAsync("document.querySelector('[name=user]').value = 'somebody'; document.querySelector('[name=password]').value = 'wrong horse battery staple'; document.querySelector('form.auth-form').submit()");
        await page.UntilAsync("location.pathname === '/account' && document.querySelector('.shell-main')");
        page.AssertNoScriptError();
    }

    private sealed record Visit(string Path, string Site, bool Cookie);

    private sealed class Visits(System.Collections.Concurrent.ConcurrentQueue<Visit> log) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext c, RequestDelegate go) =>
            {
                if (c.Request.Headers["Sec-Fetch-Dest"] == "document" && c.Request.Host.Host == "localhost")
                    log.Enqueue(new(c.Request.Path.Value!, c.Request.Headers["Sec-Fetch-Site"].ToString(), c.Request.Cookies.ContainsKey(StartAppKit.Cookie)));
                return go(c);
            });
            next(app);
        };
    }

    private sealed partial class Page
    {
        private string _token = "";

        private string Named => "http://localhost:" + new Uri(_kit.Origin).Port;

        /// <summary>The cookie as the app itself sets it: <c>SameSite=Strict</c>, on the name of this machine.</summary>
        public async Task StrictAsync()
        {
            if (_token.Length == 0) _token = (await _kit.AddPersonAsync("Test Guest", "viewer", "en")).Token;
            await SendAsync("Network.setCookie", new JsonObject { ["name"] = StartAppKit.Cookie, ["value"] = _token, ["url"] = Named, ["httpOnly"] = true, ["sameSite"] = "Strict" });
        }

        public Task SignOutAsync() => SendAsync("Network.clearBrowserCookies");

        /// <summary>A link of another site (the machine's number, not its name) is pressed.</summary>
        public async Task FromOutsideAsync(string path)
        {
            await SendAsync("Page.navigate", new JsonObject { ["url"] = "http://127.0.0.1:" + new Uri(Named).Port + "/api/health" });
            await UntilAsync("location.hostname === '127.0.0.1' && document.readyState === 'complete'");
            await EvaluateAsync($"location.href = '{Named}{path}'", leaving: true);
        }
    }
}
