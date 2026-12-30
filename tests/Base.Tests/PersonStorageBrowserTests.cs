using System.Text.Json.Nodes;
using Base.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// What a browser keeps for a person (decision 1156), measured in a real browser: another person on the same origin finds none of it, in every app; a switch of the account leaves the service worker and its push subscription alone, a sign-out does not.
/// </summary>
public partial class SoftNavBrowserTests
{
    private const string Kept = "localStorage.getItem('app.recent') + ' ' + sessionStorage.getItem('app.title')";

    private static async Task<TestPerson> SignInAsAsync(Page page, string name)
    {
        var person = await page.Kit.AddPersonAsync(name, "member", "en");
        await page.CookieAsync(person.Token);
        return person;
    }

    [Fact]
    public async Task Another_person_finds_nothing_the_first_one_left_in_the_browser_and_the_first_page_after_an_update_keeps_everything()
    {
        await using var page = await Page.OpenAsync(role: "member");          // an app without any option
        await page.LoadAsync("/", 1280);
        // what a browser held before this version: no mark yet
        await page.RunAsync("localStorage.removeItem('base.person'); sessionStorage.removeItem('base.person'); localStorage.setItem('app.recent', 'Ann'); sessionStorage.setItem('app.title', 'Ann'); caches.open('pages').then((c) => c.put('/kept', new Response('Ann')))");
        await page.LoadAsync("/overview", 1280);
        Assert.Equal("Ann Ann", await page.TextAsync(Kept));
        var mark = await page.TextAsync("localStorage.getItem('base.person')");
        Assert.Equal(mark, await page.TextAsync("document.querySelector('meta[name=base-person]').content"));
        await page.LoadAsync("/", 1280);
        Assert.Equal("Ann Ann", await page.TextAsync(Kept));          // the same person keeps it

        var ben = await SignInAsAsync(page, "ben");
        await page.LoadAsync("/overview", 1280);
        Assert.Equal("null null", await page.TextAsync(Kept));
        Assert.NotEqual(mark, await page.TextAsync("localStorage.getItem('base.person')"));
        await page.UntilAsync("window.kept === 0 || (caches.has('pages').then((has) => { window.kept = has ? 1 : 0; }), false)");
        Assert.DoesNotContain(ben.Id.ToString("N"), await page.TextAsync("localStorage.getItem('base.person')"));          // a mark, no id
        page.AssertNoScriptError();
    }

    // headless Chromium can subscribe to no push service: the stand-in is a value the registration itself holds (the navigation preload header). Like a push subscription it is gone when the registration is removed, also if a page registers the worker again
    private const string Registered = "navigator.serviceWorker.getRegistration().then((r) => r ? r.navigationPreload.getState().then((s) => s.headerValue) : 'none')";

    [Fact]
    public async Task A_switch_keeps_the_service_worker_and_its_subscription_and_a_sign_out_removes_them_as_before()
    {
        await using var page = await Page.OpenAsync(role: "member", options: o => o with { SeveralAccounts = true });
        await page.LoadAsync("/", 1280);
        await page.RunAsync("navigator.serviceWorker.ready.then((r) => r.navigationPreload.setHeaderValue('kept')).then(() => { window.set = true; })");
        await page.UntilAsync("window.set");
        Assert.Equal("kept", await page.TextAsync(Registered));
        await page.RunAsync("localStorage.setItem('app.recent', 'first')");

        // "another account": the second person signs in, then a switch back by the page's own form
        await page.PostAsync("/account-switch", "do=add");
        await SignInAsAsync(page, "ben");
        await page.LoadAsync("/", 1280);
        Assert.Equal("kept", await page.TextAsync(Registered));
        Assert.Equal("null", await page.TextAsync("String(localStorage.getItem('app.recent'))"));          // the keys are cleared by script
        var first = await page.Db.ScalarAsync<Guid>("select id from sessions where parked is not null");
        await page.LoadAsync("/account-switch", 1280);
        await page.PostAsync("/account-switch", "do=switch&id=" + first.ToString("D"));
        await page.LoadAsync("/", 1280);
        Assert.Equal("kept", await page.TextAsync(Registered));

        await page.PostAsync("/sign-out", "");
        await page.LoadAsync("/sign-in", 1280);
        Assert.NotEqual("kept", await page.TextAsync(Registered));
    }

    private sealed partial class Page
    {
        public StartAppKit Kit => _kit;
        public TestDb Db => _db;

        public Task CookieAsync(string token) => SendAsync("Network.setCookie", new JsonObject { ["name"] = StartAppKit.Cookie, ["value"] = token, ["url"] = _kit.Origin });

        /// <summary>A whole page load by a form of the page, with the session's token the page holds, and wait for the page that answers.</summary>
        public async Task PostAsync(string path, string body)
        {
            await RunAsync($"{{ window.__left = 1; const f = document.createElement('form'); f.method = 'post'; f.action = '{path}'; const token = document.querySelector('input[name=_token]')?.value; for (const [k, v] of new URLSearchParams('{body}' + (token ? '&_token=' + encodeURIComponent(token) : ''))) {{ const i = document.createElement('input'); i.name = k; i.value = v; f.append(i); }} document.body.append(f); f.submit(); }}");
            await UntilAsync("window.__left !== 1 && document.readyState === 'complete'");
            await Task.Delay(300, Ct);
        }
    }
}
