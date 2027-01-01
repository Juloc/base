namespace Base.Tests;

/// <summary>The loading bar (decision 1176): which navigation gets it (node); what it does in a browser is in <c>SoftNavBrowserTests.Going</c>.</summary>
public class GoingTests
{
    [Fact]
    public async Task Which_navigation_gets_the_bar_is_checked_in_node()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-going-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Going", "Going.js"), Path.Combine(dir.FullName, "Going.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "going.test.mjs"), Path.Combine(dir.FullName, "going.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "going.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
