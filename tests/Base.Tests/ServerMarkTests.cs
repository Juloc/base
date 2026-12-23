using System.Text.Json;
using Base.Ui;

namespace Base.Tests;

/// <summary>The mark of a machine (decision 963): the server and the script give what the shared table says. No database.</summary>
public class ServerMarkTests
{
    private sealed record Expected(int Colour, string Label);
    private sealed record Example(string Key, string Name, int? Colour, string Label, Expected Expect);

    private static string Js(string file) => Repo.Path_("tests", "Base.Tests", "js", file);

    [Fact]
    public void Colour_and_label_are_those_of_the_shared_table()
    {
        var examples = JsonSerializer.Deserialize<List<Example>>(File.ReadAllText(Js("server-mark-examples.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.NotEmpty(examples);
        foreach (var x in examples) Assert.Equal(x.Expect, new Expected(ServerMark.ColourOf(x.Key, x.Colour), ServerMark.LabelOf(x.Name, x.Label)));
        Assert.Equal("", ServerMark.CleanLabel("abcd"));
        Assert.Equal("\U0001F5A5\uFE0FA", ServerMark.CleanLabel("\U0001F5A5\uFE0FA"));
    }

    [Fact]
    public async Task The_script_gives_the_same_as_the_server()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-mark-");
        try
        {
            var script = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "ServerMark", "ServerMark.js"));
            File.WriteAllText(Path.Combine(dir.FullName, "ServerMark.mjs"), script.Replace("'./dom.js'", "'./dom.mjs'", StringComparison.Ordinal));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "dom.js"), Path.Combine(dir.FullName, "dom.mjs"));
            File.Copy(Js("server-mark.test.mjs"), Path.Combine(dir.FullName, "server-mark.test.mjs"));
            File.Copy(Js("server-mark-examples.json"), Path.Combine(dir.FullName, "server-mark-examples.json"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "server-mark.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
