using Base.Web.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>A mail in a narrow locked frame (decision 1182), measured in a real browser: six made-up mails, none scrolls sideways at a phone's width, and the one that adapts by itself is not scaled. With <c>MAIL_PICTURES</c> the pictures are kept.</summary>
public partial class SoftNavBrowserTests
{
    private const string Words = "<p style=\"font:14px/1.5 sans-serif\">Hello Mia, your games and apps of the week are here. Have a look at what is new this month.</p>";

    private static string Wide(int width) => "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='" + width + "' height='" + width / 4 + "'%3E%3Crect width='100%25' height='100%25' fill='%234a7'/%3E%3Ccircle cx='95%25' cy='50%25' r='8%25' fill='%23fc3'/%3E%3C/svg%3E";

    private static readonly (string Name, string Html)[] Mails =
    [
        ("table600", "<table width=\"600\" align=\"center\" cellpadding=\"0\"><tr><td><img src=\"" + Wide(600) + "\" width=\"600\" alt=\"\">" + Words + "<table width=\"100%\"><tr><td>" + Words + "</td><td>" + Words + "</td></tr></table></td></tr></table>"),
        ("minwidth", "<div style=\"min-width:600px;background:#eef\"><h2>Newsletter</h2>" + Words + "<p>https://example.com/" + new string('a', 140) + "</p></div>"),
        ("responsive", "<style>.box{width:600px}@media only screen and (max-width:600px){.box{width:100%!important}}</style><table class=\"box\" width=\"600\"><tr><td>" + Words + "</td></tr></table>"),
        ("plain", "<p>Hello Mia,</p><p>see you at 5.</p>"),
        ("picture", "<table><tr><td><img src=\"" + Wide(1200) + "\" width=\"1200\" alt=\"\">" + Words + "</td></tr></table>"),
        ("order", "<table width=\"640\" style=\"font:14px sans-serif\"><tr><th>Article</th><th>Number</th><th>Price</th></tr>" + string.Concat(Enumerable.Range(1, 30).Select(i => "<tr><td>Garden chair, oak, model " + i + "</td><td>EX-2027-000" + i + "</td><td nowrap>12,90 EUR</td></tr>")) + "</table>"),
    ];

    [Fact]
    public async Task A_mail_fits_a_narrow_frame_and_one_that_adapts_is_not_scaled()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "LockedFrame", "LockedFrame.css");
        await using var page = await Page.OpenAsync(map: app =>
        {
            foreach (var (name, html) in Mails) app.MapGet("/fit/" + name, (HttpContext c) => LockedHtml.WriteAsync(c, html, false)).AllowAnonymous();
            // the frames as LockedFrame writes them: three heights, and a b-locked with two frames
            app.MapGet("/fit-host/{name}", (HttpContext c, string name) =>
            {
                c.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'unsafe-inline'";
                c.Response.ContentType = "text/html; charset=utf-8";
                var frame = "<iframe sandbox=\"" + Base.Ui.LockedFrame.Sandbox + "\" src=\"/fit/" + name + "\" class=\"locked-frame";
                return c.Response.WriteAsync("<!doctype html><meta name=\"viewport\" content=\"width=device-width\"><style>:root{color-scheme:light dark;--s3:.75rem;--r-m:8px}body{margin:1rem}" + css + "</style><div class=\"locked\">"
                    + frame + " locked-short\"></iframe>" + frame + " locked-medium\"></iframe>"
                    + "<div class=\"locked-swap\">" + frame + "\"></iframe>" + frame + " locked-behind\"></iframe></div></div>");
            }).AllowAnonymous();
        });
        var folder = Environment.GetEnvironmentVariable("MAIL_PICTURES");
        foreach (var (name, _) in Mails)
        {
            await page.FrameWidthAsync(390);   // the mail's own document: a frame has no phone viewport of its own
            await page.LoadAsync("/fit/" + name, 390);
            Assert.True(await page.NumberAsync("document.documentElement.scrollWidth") <= 390, name + " scrolls sideways: " + await page.NumberAsync("document.documentElement.scrollWidth"));
            var zoom = await page.TextAsync("getComputedStyle(document.body).zoom");
            if (name is "responsive" or "plain" or "picture") Assert.Equal("1", zoom); else Assert.NotEqual("1", zoom);
            if (folder is not { Length: > 0 }) continue;
            foreach (var width in new[] { 360, 390, 768, 1440 })
                foreach (var scheme in new[] { "light", "dark" })
                {
                    await page.SchemeAsync(scheme);
                    await page.WidthAsync(width, 1500);
                    await page.LoadAsync("/fit-host/" + name, width);
                    await Task.Delay(300, TestContext.Current.CancellationToken);
                    await page.PictureAsync(Path.Combine(folder, $"{name}-{width}-{scheme}.png"));
                }
        }
    }

    [Fact]
    public void A_scaled_mail_gets_a_lower_frame_and_a_table_only_Outlook_reads_does_not_scale()
    {
        var text = Words + Words + Words;
        Assert.Equal(Base.Ui.LockedSize.Medium, LockedHtml.SizeOf(text));
        Assert.Equal(Base.Ui.LockedSize.Short, LockedHtml.SizeOf("<table width=\"600\"><tr><td>" + text + "</td></tr></table>"));
        Assert.Equal(Base.Ui.LockedSize.Medium, LockedHtml.SizeOf(Mails[5].Html));
        Assert.DoesNotContain("zoom", LockedHtml.Prepare("<!--[if mso]><table width=\"600\"><![endif]--><div style=\"max-width:600px\">a</div>"));
        Assert.Contains("zoom", LockedHtml.Prepare("<table width='600'><tr><td>a</td></tr></table>"));
    }

    private sealed partial class Page
    {
        public Task FrameWidthAsync(int width) => SendAsync("Emulation.setDeviceMetricsOverride", new System.Text.Json.Nodes.JsonObject { ["width"] = width, ["height"] = 844, ["deviceScaleFactor"] = 1, ["mobile"] = false });

        public Task SchemeAsync(string scheme) => SendAsync("Emulation.setEmulatedMedia", new System.Text.Json.Nodes.JsonObject { ["features"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["name"] = "prefers-color-scheme", ["value"] = scheme }) });
    }
}
