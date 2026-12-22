using Base.Ui;

namespace Base.Tests;

/// <summary>The swipe to the next and previous page (<c>SwipeNav</c>, <c>SwipeNav.js</c>, decision 910).</summary>
public class SwipeNavTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("swipe.label", "Steps"), ("calbar.previous", "Back"), ("calbar.next", "On")));

    [Fact]
    public void The_two_steps_are_links_and_an_area_wraps_its_parts()
    {
        var alone = Render(new SwipeNav("/p", "/n"));
        Assert.Contains("href=\"/p\" data-swipe=\"prev\">Back</a>", alone);
        Assert.Contains("href=\"/n\" data-swipe=\"next\">On</a>", alone);
        Assert.DoesNotContain("data-swipe-area", alone);
        var wrapped = Render(new SwipeNav("/p", "/n", new Text("days")));
        Assert.StartsWith("<div class=\"swipe-area\" data-swipe-area>", wrapped);
        Assert.EndsWith("</div>", wrapped);
        Assert.Contains("days", wrapped);
    }

    [Fact]
    public void The_listeners_are_passive()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "SwipeNav", "SwipeNav.js");
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Count(js, "addEventListener\\('touch[a-z]+', (\\(e\\) => \\{|drop, on\\))"));
        Assert.Contains("const on = { passive: true, signal };", js);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Count(js, "(\\}|drop), on\\);"));
        Assert.DoesNotContain("preventDefault", js);
    }

    [Fact]
    public async Task The_script_decides_as_its_tests_say()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-swipe-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "SwipeNav", "SwipeNav.js"), Path.Combine(dir.FullName, "SwipeNav.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "swipe-nav.test.mjs"), Path.Combine(dir.FullName, "swipe-nav.test.mjs"));
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "swipe-nav.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, output + error);
        }
        finally { dir.Delete(true); }
    }
}
