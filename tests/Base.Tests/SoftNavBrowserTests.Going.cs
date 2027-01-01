using System.Text.Json.Nodes;
using Base.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The loading bar (decision 1176) in a real browser, in the same app and with the same page driver as the soft page change. The app's pages may be framed by their own origin here (a startup filter of the test), and an
/// address with <c>slow=</c> answers that many milliseconds late.
/// </summary>
public partial class SoftNavBrowserTests
{
    private const string Child = "document.getElementById('child').contentWindow";
    private const string Shown = Child + ".document.documentElement.getAttribute('data-going') === 'on'";

    private sealed class Framed : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (ctx, go) =>
            {
                ctx.Items[SecurityHeaders.OwnPlaceKey] = true;
                if (int.TryParse(ctx.Request.Query["slow"], out var ms)) await Task.Delay(ms, ctx.RequestAborted);
                await go(ctx);
            });
            next(app);
        };
    }

    private static Task<Page> GoingPageAsync() => Page.OpenAsync(role: "admin", bar: false, configure: b => b.Services.AddSingleton<IStartupFilter, Framed>(), map: app =>
    {
        app.MapGet("/going/file", () => Results.File("x"u8.ToArray(), "application/octet-stream", "x.txt"));
        app.MapGet("/going/none", () => Results.NoContent());
        app.MapGet("/going/quick", () => Results.Content("<!doctype html><title>quick</title><p>quick</p>", "text/html"));
    });

    [Fact]
    public async Task The_bar_shows_on_a_slow_page_in_a_frame_and_is_gone_when_the_page_stays()
    {
        await using var page = await GoingPageAsync();
        await page.FrameAsync("/base/catalog");

        // a slow page: the bar and the mark of the pressed link, then the new page and back without a bar
        await page.PressAsync("/base/catalog?slow=1500");
        await page.UntilAsync(Shown);
        Assert.True(await page.IsAsync($"{Child}.document.querySelector('#going-link').hasAttribute('data-going')"));
        Assert.True(await page.IsAsync($"getComputedStyle({Child}.document.querySelector('b-going')).display === 'block'"));
        await page.UntilAsync($"{Child}.location.search === '?slow=1500' && {Child}.document.readyState === 'complete'");
        Assert.False(await page.IsAsync(Shown));
        await page.RunAsync($"{Child}.history.back()");
        await page.UntilAsync($"{Child}.location.search === '' && {Child}.document.readyState === 'complete' && {Child}.customElements.get('b-going')");
        Assert.False(await page.IsAsync(Shown));

        // a fast page never shows it (the observer of the old document writes into the top page)
        await page.RunAsync($"window.__shown = false; new MutationObserver(() => {{ if ({Child}.document.documentElement.hasAttribute('data-going')) window.__shown = true; }}).observe({Child}.document.documentElement, {{ attributes: true }})");
        await page.PressAsync("/going/quick");
        await page.UntilAsync($"{Child}.location.pathname === '/going/quick' && {Child}.document.readyState === 'complete'");
        Assert.False(await page.IsAsync("window.__shown"));
        await page.RunAsync($"{Child}.history.back()");
        await page.UntilAsync($"{Child}.location.pathname === '/base/catalog' && {Child}.document.readyState === 'complete' && {Child}.customElements.get('b-going')");

        // a file to save and a 204 leave the page: the cookie of the server ends the bar
        foreach (var address in new[] { "/going/file?slow=700", "/going/none?slow=700" })
        {
            await page.PressAsync(address);
            await page.UntilAsync(Shown);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await page.UntilAsync("!(" + Shown + ")");
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), address + " left the bar running");
            Assert.False(await page.IsAsync($"{Child}.document.querySelector('#going-link').hasAttribute('data-going')"));
        }

        // stopped by the browser (Escape, or "stay" at a question): the abort ends it
        await page.PressAsync("/base/catalog?slow=5000");
        await page.UntilAsync(Shown);
        await page.RunAsync($"{Child}.stop()");
        await page.UntilAsync("!(" + Shown + ")");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_cancelled_leave_ends_the_bar_and_a_plain_tab_has_none()
    {
        await using var page = await GoingPageAsync();
        await page.FrameAsync("/base/catalog");
        await page.PressAsync("/base/catalog?slow=5000", ask: true);
        await page.AnswerLeaveAsync(stay: true);
        await Task.Delay(400, TestContext.Current.CancellationToken);
        Assert.False(await page.IsAsync($"{Child}.document.documentElement.hasAttribute('data-going')"));
        Assert.False(await page.IsAsync($"{Child}.document.querySelector('#going-link').hasAttribute('data-going')"));

        await page.RunAsync("document.getElementById('child').remove()");       // its question would hold the leave of the whole page
        await page.LoadAsync("/base/catalog?only=locked-frame", 1280);
        await page.UntilAsync("customElements.get('b-going')");
        await page.RunAsync("const a = Object.assign(document.createElement('a'), { id: 'going-link', href: '/base/catalog?slow=1500' }); document.body.append(a); setTimeout(() => a.click(), 0)");
        await Task.Delay(600, TestContext.Current.CancellationToken);
        Assert.False(await page.IsAsync("document.documentElement.hasAttribute('data-going')"), "a tab has the browser's own sign");
        page.AssertNoScriptError();
    }

    private sealed partial class Page
    {
        /// <summary>The start page with this page of the app in a frame, as the desk of a hub shows it.</summary>
        public async Task FrameAsync(string path)
        {
            await LoadAsync("/base/catalog?only=locked-frame", 1280);
            await RunAsync($"document.body.replaceChildren(Object.assign(document.createElement('iframe'), {{ id: 'child', src: '{path}', width: 900, height: 700 }}))");
            await UntilAsync($"{Child}.location.pathname === '{path.Split('?')[0]}' && {Child}.document.readyState === 'complete' && {Child}.customElements.get('b-going')");
        }

        /// <summary>A real press on a link of that address in the frame (a browser asks before it is left only after a person's press). <paramref name="ask"/>: the page asks before it is left.</summary>
        public async Task PressAsync(string href, bool ask = false)
        {
            await RunAsync($$"""
                {{{Child}}.document.getElementById('going-link')?.remove();
                const doc = {{Child}}.document, a = Object.assign(doc.createElement('a'), { id: 'going-link', href: '{{href}}', textContent: 'go on' });
                doc.body.prepend(a); {{Child}}.scrollTo(0, 0);
                {{(ask ? Child + ".addEventListener('beforeunload', (e) => e.preventDefault());" : "")}}}
                """);
            var at = (await TextAsync($"(() => {{ const f = document.getElementById('child').getBoundingClientRect(), r = {Child}.document.getElementById('going-link').getBoundingClientRect(); return Math.round(f.x + r.x + 4) + ' ' + Math.round(f.y + r.y + r.height / 2); }})()")).Split(' ').Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            foreach (var type in new[] { "mousePressed", "mouseReleased" })
            {
                var press = new JsonObject { ["type"] = type, ["x"] = at[0], ["y"] = at[1], ["button"] = "left", ["buttons"] = type == "mouseReleased" ? 0 : 1, ["clickCount"] = 1 };
                // the release of a link that asks is answered only when the question is: do not wait for it
                if (ask && type == "mouseReleased") await PostAsync("Input.dispatchMouseEvent", press); else await SendAsync("Input.dispatchMouseEvent", press);
            }
        }

        private async Task PostAsync(string method, JsonObject parameters)
        {
            var message = new JsonObject { ["id"] = ++_id, ["method"] = method, ["params"] = parameters };
            await _socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(message.ToJsonString()), System.Net.WebSockets.WebSocketMessageType.Text, true, Ct);
        }

        /// <summary>Answers the browser's own question "leave this page?"; without one the command fails and so does the test.</summary>
        public async Task AnswerLeaveAsync(bool stay)
        {
            await Task.Delay(600, Ct);
            await SendAsync("Page.handleJavaScriptDialog", new JsonObject { ["accept"] = !stay });
        }
    }
}
