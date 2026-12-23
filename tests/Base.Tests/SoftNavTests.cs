using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The bar at the bottom of the frame (<c>BaseAppOptions.FrameBar</c>) and the soft page change that keeps it alive (<c>b-softnav</c>).</summary>
public class SoftNavTests
{
    private sealed class Bar : IComponent
    {
        public void Write(ref Html h) { h.Open(Tag.Span); h.Text("the app's bar"); h.Close(Tag.Span); }
    }

    [Fact]
    public async Task An_app_without_a_frame_bar_has_the_page_it_had_before()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/", member.Token)));

        foreach (var trace in new[] { "frame-bar", "data-keep", "b-framebar", "b-softnav", "FrameBar", "SoftNav" })
            Assert.DoesNotContain(trace, html);
        Assert.Contains("<div class=\"pill\"><nav class=\"shell-tabs\"", html);       // the box of the pill begins with the places, as before
    }

    [Fact]
    public async Task With_a_frame_bar_the_frame_writes_it_once_hidden_first_in_the_pill()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { FrameBar = () => new Bar() });
        var member = await kit.AddPersonAsync("Test Person", "member");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/", member.Token)));

        Assert.Single(Regex.Matches(html, "data-keep=\"frame\""));
        Assert.Contains("<div class=\"pill\"><div class=\"frame-bar\" data-keep=\"frame\" hidden=\"\"><b-framebar><span>the app&#39;s bar</span></b-framebar><b-softnav hidden=\"\"></b-softnav></div><nav class=\"shell-tabs\"", html);
        foreach (var file in new[] { "c/FrameBar.css", "c/FrameBar.js", "c/SoftNav.js" })
            Assert.Single(Regex.Matches(html, "/a/[0-9a-f]{16}/" + Regex.Escape(file) + "\""));
    }

    [Fact]
    public async Task The_demo_page_of_the_catalogue_writes_its_own_bar()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog/bar", member.Token)));

        Assert.Contains("data-keep=\"frame\"", html);
        Assert.Contains("<b-bardemo", html);
    }

    [Fact]
    public async Task What_the_soft_page_change_decides_is_checked_in_node()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-softnav-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "SoftNav", "SoftNavPlan.js"), Path.Combine(dir.FullName, "SoftNavPlan.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "soft-nav-plan.test.mjs"), Path.Combine(dir.FullName, "soft-nav-plan.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "soft-nav-plan.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
        var script = Repo.Read("src", "Base.Ui", "Components", "SoftNav", "SoftNav.js");
        Assert.DoesNotMatch(@"innerHTML|insertAdjacentHTML|eval\(|method:", script);     // a get only, and no markup from a string (SEC-05)
    }
}
