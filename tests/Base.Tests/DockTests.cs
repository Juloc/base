namespace Base.Tests;

/// <summary>The phone's bar of places (<c>Dock.js</c>): how wide each slot is at least, one pure function, run in node.</summary>
public class DockTests
{
    [Fact]
    public async Task Up_to_five_places_stand_in_the_phones_bar_with_their_whole_names()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-dock-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Dock", "Dock.js"), Path.Combine(dir.FullName, "Dock.mjs"));
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), """{ "type": "module" }""");
            File.WriteAllText(Path.Combine(dir.FullName, "dom.js"), "export const onPage = () => {};\n");       // the page wiring is not run here
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "dock-slots.test.mjs"), Path.Combine(dir.FullName, "dock-slots.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "dock-slots.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
