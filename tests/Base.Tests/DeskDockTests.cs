using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>
/// The pills an app shows in the desk's dock (decision 475, SEC-05): the filter that decides which messages the desk takes runs in node (it is one pure function, <c>DockFilter.js</c>); the desk and the helper are read for the things that must
/// never be there (markup from a message, a target origin of "*").
/// </summary>
public class DeskDockTests
{
    private static string Desk => Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "Desk.js");
    private static string Helper => Repo.Read("src", "Base.Ui", "Kit", "dock.js");

    [Fact]
    public async Task The_message_filter_takes_only_the_listed_app_its_origin_and_its_frame_and_only_plain_text_in_the_fixed_shape()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here; the desk and the helper are still read by the tests beside this one");
        var dir = Directory.CreateTempSubdirectory("base-dock-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "DeskFrame", "DockFilter.js"), Path.Combine(dir.FullName, "DockFilter.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "dock-filter.test.mjs"), Path.Combine(dir.FullName, "dock-filter.test.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "dock-helper.test.mjs"), Path.Combine(dir.FullName, "dock-helper.test.mjs"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Kit", "dock.js"), Path.Combine(dir.FullName, "dock.src.js"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", dir.FullName]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void The_desk_draws_the_pills_from_text_only_and_answers_only_to_the_exact_origin_of_the_frame()
    {
        var desk = Desk;
        Assert.DoesNotContain("innerHTML", desk);
        Assert.DoesNotContain("outerHTML", desk);
        Assert.DoesNotContain("insertAdjacentHTML", desk);
        Assert.Single(Regex.Matches(desk, "DOMParser"));                                       // only to read the server's own page for data-dock (the parsed document is never inserted)
        Assert.DoesNotContain("importNode(doc", desk);
        Assert.Contains("requestAnimationFrame(this.#flush)", desk);                           // one message per window per frame
        Assert.DoesNotContain("createContextualFragment", desk);
        Assert.Single(Regex.Matches(desk, @"addEventListener\('message'"));                    // ONE listener
        Assert.Contains("acceptDock(e, ", desk);
        Assert.Contains("f.contentWindow === e.source", desk);
        // every message to a frame names its origin, never "*"
        var posts = Regex.Matches(desk, @"postMessage\(([^;]*)\);");
        Assert.Equal(2, posts.Count);                                                          // hello and pick, nothing else
        foreach (Match m in posts) { Assert.DoesNotContain("'*'", m.Groups[1].Value); Assert.EndsWith("origin", m.Groups[1].Value.Trim()); }
        Assert.Contains("aria-current", desk);
        Assert.Contains("textContent", desk);
        Assert.Contains("img.src = item.icon", desk);                                          // the one image: a property, no markup
    }

    [Fact]
    public void The_helper_posts_to_the_parent_at_the_desk_origin_only_and_hears_only_that_parent()
    {
        var helper = Helper;
        Assert.DoesNotContain("'*'", helper);
        Assert.DoesNotContain("\"*\"", helper);
        Assert.DoesNotContain("innerHTML", helper);
        Assert.Matches(@"window\.parent\.postMessage\(\{ t: 'base\.dock', items: last \}, desk\)", helper);
        Assert.Contains("e.source !== window.parent || e.origin !== desk", helper);
        Assert.Contains("window.parent !== window", helper);                                   // not framed: nothing
    }
}
