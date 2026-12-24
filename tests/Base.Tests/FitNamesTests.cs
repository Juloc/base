using System.Text.Json;
using Base.Ui;

namespace Base.Tests;

/// <summary>The words of a filter's field with several choices: one table of cases (<c>js/fit-names.json</c>), run by the server's rule and by the script's.</summary>
public class FitNamesTests
{
    private sealed record Case(string[] Names, int Fit, string Head, string Tail);

    [Fact]
    public void TheServerSaysWhatTheTableSays()
    {
        var cases = JsonSerializer.Deserialize<Case[]>(File.ReadAllText(Repo.Path_("tests", "Base.Tests", "js", "fit-names.json")), JsonSerializerOptions.Web)!;
        foreach (var c in cases) Assert.Equal((c.Head, c.Tail), FitNames.Fit(c.Names, c.Fit));
    }

    [Fact]
    public async Task TheScriptSaysTheSame()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-fit-names-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Dropdown", "FitNames.js"), Path.Combine(dir.FullName, "FitNames.js"));
            foreach (var f in new[] { "fit-names.test.mjs", "fit-names.json" }) File.Copy(Repo.Path_("tests", "Base.Tests", "js", f), Path.Combine(dir.FullName, f));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "fit-names.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, output);
        }
        finally { dir.Delete(true); }
    }
}
