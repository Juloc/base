using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary><c>BaseAppOptions.AppTouch</c> (decision 996): no zoom and no selecting of the surface on a phone, for the app that names it and for no other.</summary>
public class AppTouchTests
{
    private const string Plain = "width=device-width, initial-scale=1";

    private static async Task<(string SignedIn, string Error)> PagesAsync(StartAppKit kit)
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await kit.AddRealPersonAsync("root", "admin");
        var page = await kit.Client.SendAsync(kit.Get("/", admin.Token), ct);
        page.EnsureSuccessStatusCode();
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType!.ToString());
        var ask = new HttpRequestMessage(HttpMethod.Get, "/nowhere-at-all");
        ask.Headers.Add("Accept", "text/html");
        var error = await kit.Client.SendAsync(ask, ct);
        return (await page.Content.ReadAsStringAsync(ct), await error.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task Without_the_switch_no_page_holds_a_trace_of_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var (page, error) = await PagesAsync(kit);
        foreach (var html in new[] { page, error })
        {
            Assert.Contains("<meta name=\"viewport\" content=\"" + Plain + "\">", html);
            Assert.DoesNotContain("app-touch", html);
            Assert.DoesNotContain("AppTouch", html);
            Assert.DoesNotContain("user-scalable", html);
        }
    }

    [Fact]
    public async Task With_the_switch_every_page_has_the_class_the_viewport_and_the_two_files_and_nothing_else_changes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppTouch = true });
        var (page, error) = await PagesAsync(kit);
        foreach (var html in new[] { page, error })
        {
            Assert.StartsWith("<!doctype html><html class=\"app-touch\" lang=\"", html);
            Assert.Contains("<meta name=\"viewport\" content=\"" + Plain + ", maximum-scale=1, user-scalable=no\">", html);
            var css = Regex.Match(html, @"<link rel=""stylesheet"" href=""(/a/[^/""]+/c/AppTouch\.css)"">");
            var script = Regex.Match(html, @"<script type=""module"" src=""(/a/[^/""]+/c/AppTouch\.js)""></script>");
            Assert.True(css.Success && script.Success);
            Assert.Equal(css.Index, html.IndexOf("<link rel=\"stylesheet\"", StringComparison.Ordinal));      // first of all: its layer is the lowest
            foreach (var file in new[] { css, script }) Assert.True((await kit.Client.GetAsync(file.Groups[1].Value, ct)).IsSuccessStatusCode);
            var sheet = await kit.Client.GetStringAsync(css.Groups[1].Value, ct);
            Assert.Contains("@layer apptouch", sheet);
            Assert.DoesNotContain("@layer parts", sheet);
        }
        // dock.js names the same files by their versioned addresses, for a program whose desk asks for no zoom
        var assets = kit.App.Services.GetRequiredService<Base.Ui.Assets>();
        var helper = await kit.Client.GetStringAsync(assets.Url("dock.js"), ct);
        Assert.Contains("new URL('" + assets.Url("c/AppTouch.css") + "', import.meta.url)", helper);
        Assert.Contains("new URL('" + assets.Url("c/AppTouch.js") + "', import.meta.url)", helper);
        // taking the additions out gives a page without any trace: the switch adds, it changes nothing else
        var bare = Regex.Replace(error, @"<link rel=""stylesheet"" href=""/a/[^/""]+/c/AppTouch\.css"">|<script type=""module"" src=""/a/[^/""]+/c/AppTouch\.js""></script>", "")
            .Replace("<html class=\"app-touch\" ", "<html ").Replace(", maximum-scale=1, user-scalable=no", "");
        await using var db2 = await TestDb.CreateAsync(migrate: false);
        await using var plain = await StartAppKit.StartAsync(db2);
        Assert.Equal((await PagesAsync(plain)).Error, bare);
    }
}
