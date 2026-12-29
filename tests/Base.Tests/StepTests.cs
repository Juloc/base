namespace Base.Tests;

/// <summary>Back closes the topmost window over the page first (decision 1067, Step.js): the layers, the queue and what a popstate means, run by node against a made-up history.</summary>
public class StepTests
{
    private static string Module(string folder, string file) =>
        Repo.Read("src", "Base.Ui", "Components", folder, file).Replace("'./dom.js'", "'./dom.mjs'").Replace("'./LeaveGuard.js'", "'./LeaveGuard.mjs'").Replace("'./Step.js'", "'./Step.mjs'").Replace("'./NewVersion.js'", "'./NewVersion.mjs'");

    /// <summary>The modules Return.js imports beside dom.js, for a test that runs it in node.</summary>
    internal static void Modules(string dir)
    {
        File.WriteAllText(Path.Combine(dir, "Step.mjs"), Module("Return", "Step.js"));
        File.WriteAllText(Path.Combine(dir, "LeaveGuard.mjs"), Module("LeaveGuard", "LeaveGuard.js"));
        File.WriteAllText(Path.Combine(dir, "NewVersion.mjs"), Module("Return", "NewVersion.js"));
    }

    [Fact]
    public async Task The_windows_over_the_page_and_the_history()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-step-");
        try
        {
            Modules(dir.FullName);
            File.WriteAllText(Path.Combine(dir.FullName, "Return.mjs"), Module("Return", "Return.js"));
            File.WriteAllText(Path.Combine(dir.FullName, "dom.mjs"), Module("Script", "dom.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "step.test.mjs"), Path.Combine(dir.FullName, "step.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "step.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
