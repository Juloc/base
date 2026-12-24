namespace Base.Tests;

/// <summary>Runs a pure module of the desk in node: the files of <c>src/Base.Ui/Components/DeskFrame</c> are copied under their own names into a temporary folder (so their relative imports work) with one test file of <c>tests/Base.Tests/js</c>.</summary>
internal static class NodeRun
{
    public static async Task Test(string testFile, CancellationToken ct, params string[] modules)
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-desk-node-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            foreach (var m in modules) File.Copy(Repo.Path_(["src", "Base.Ui", "Components", .. m.Contains('/') ? m.Split('/') : ["DeskFrame", m]]), Path.Combine(dir.FullName, Path.GetFileName(m)));          // "Folder/File.js" names another part
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", testFile), Path.Combine(dir.FullName, testFile));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", testFile]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(ct);
            var error = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
