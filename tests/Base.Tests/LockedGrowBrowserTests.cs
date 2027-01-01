using Base.Web.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>A locked frame as high as its mail (decision 1184), measured in a real browser: the six mails of <c>LockedFitBrowserTests</c>, the second of two frames, and hostile heights. With <c>MAIL_PICTURES</c> the pictures are kept.</summary>
public partial class SoftNavBrowserTests
{
    private const string Heights = "[...document.querySelectorAll('.locked > iframe, .locked > .locked-swap')].map((f) => f.offsetHeight).join(' ')";

    [Fact]
    public void Only_the_apps_own_origin_may_learn_the_height()
    {
        var body = LockedHtml.Prepare("<meta name=\"responsive-embedded-sizing\" content=\"allow-origins=*\"><p>a</p>", origin: "https://app.example.com");
        Assert.Contains("<meta name=\"responsive-embedded-sizing\" content=\"allow-origins=https://app.example.com\">", body);
        Assert.DoesNotContain("allow-origins=*", body);
    }

    [Fact]
    public async Task A_frame_is_as_high_as_its_mail_with_a_floor_and_a_ceiling()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "LockedFrame", "LockedFrame.css");
        var script = Repo.Read("src", "Base.Ui", "Components", "LockedFrame", "LockedFrame.js");
        (string Name, string Html)[] odd =
        [
            ("huge", "<div style=\"height:100000px\">x</div>"), ("viewport", "<div style=\"height:100vh;border-bottom:50px solid\">x</div><p>y</p>"), ("empty", ""),
            ("full", "<style>html,body{height:100%}</style><div style=\"height:900px\">x</div>"),
        ];
        var all = Mails.Concat(odd).ToArray();
        await using var page = await Page.OpenAsync(map: app =>
        {
            foreach (var (name, html) in all) app.MapGet("/grow/" + name, (HttpContext c) => LockedHtml.WriteAsync(c, html, false)).AllowAnonymous();
            app.MapGet("/grow.js", () => Results.Text(script, "text/javascript")).AllowAnonymous();
            // frames as LockedFrame writes them; "swap" is a b-locked whose second answer is the longer one
            app.MapGet("/grow-host/{names}", (HttpContext c, string names) =>
            {
                c.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'unsafe-inline'";
                c.Response.ContentType = "text/html; charset=utf-8";
                var frames = string.Concat(names.Split(',').Select(n => n == "swap"
                    ? "<b-locked class=\"locked-swap\" data-first=\"/grow/plain\" data-then=\"/grow/order\" data-sandbox=\"" + Base.Ui.LockedFrame.Sandbox + "\" data-title=\"x\"></b-locked>"
                    : "<iframe sandbox=\"" + Base.Ui.LockedFrame.Sandbox + "\" loading=\"lazy\" src=\"/grow/" + n + "\" class=\"locked-frame\"></iframe>"));
                return c.Response.WriteAsync("<!doctype html><meta name=\"viewport\" content=\"width=device-width\"><style>:root{color-scheme:light dark;--s3:.75rem;--r-m:8px}body{margin:1rem}" + css + "</style><div class=\"locked\">" + frames + "</div><script type=\"module\" src=\"/grow.js\"></script>");
            }).AllowAnonymous();
        });
        await page.LoadAsync("/grow-host/plain", 390);
        Assert.SkipWhen(await page.TextAsync("String(CSS.supports('frame-sizing', 'content-height'))") != "true", "this Chromium has no frame-sizing");
        foreach (var width in new[] { 390, 1440 })
        {
            await page.WidthAsync(width, 900);
            await page.LoadAsync("/grow-host/" + string.Join(',', all.Select(m => m.Name)) + ",swap", width);
            // lazy frames load as they come near
            for (var y = 0; y < 40000; y += 700) { await page.RunAsync($"scrollTo(0, {y})"); await Task.Delay(30, TestContext.Current.CancellationToken); }
            await Task.Delay(700, TestContext.Current.CancellationToken);
            var h = (await page.TextAsync(Heights)).Split(' ').Select(int.Parse).ToArray();
            Measured(width + ": " + string.Join(' ', all.Select((m, i) => m.Name + "=" + h[i])) + " swap=" + h[^1]);
            var at = all.Select((m, i) => (m.Name, Height: h[i])).ToDictionary(x => x.Name, x => x.Height);
            Assert.Equal(16002, at["huge"]);          // the ceiling and the border
            Assert.InRange(at["empty"], 96, 152);          // a mail without a doctype fills at least the 150 px a frame starts with
            Assert.InRange(at["plain"], 96, 152);
            Assert.InRange(at["viewport"], 96, 400);
            Assert.InRange(at["full"], 900, 930);
            Assert.InRange(at["order"], width == 390 ? 300 : 600, width == 390 ? 480 : 900);
            Assert.InRange(at["table600"], 150, 460);
            Assert.Equal(at["order"], h[^1]);          // two frames: the box has the height of the one that shows
        }
        if (Environment.GetEnvironmentVariable("MAIL_PICTURES") is not { Length: > 0 } folder) return;
        foreach (var width in new[] { 390, 1440 })
        {
            await page.WidthAsync(width, width == 390 ? 2600 : 3200);
            await page.LoadAsync("/grow-host/" + string.Join(',', Mails.Select(m => m.Name)), width);
            await Task.Delay(700, TestContext.Current.CancellationToken);
            await page.PictureAsync(Path.Combine(folder, $"grow-{width}.png"));
        }
    }
}
