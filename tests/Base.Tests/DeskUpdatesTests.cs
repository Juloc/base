using Base.Ui;

namespace Base.Tests;

/// <summary>The updates on the desk (decision 903): the key left of the clock, the sheet while the desk's own server is updated, and what the script takes from the server's answer.</summary>
public class DeskUpdatesTests
{
    private static readonly (string, string)[] Words = [.. new[] { "desk.updates", "desk.update_self", "desk.update_s1", "desk.update_s2", "desk.update_s3", "desk.update_s4", "desk.update_s5", "desk.update_hint" }.Select(k => (k, k))];

    private static string Key(DeskUpdates d) => HtmlWriterTests.Render((ref Html h) => new DeskUpdatesKey(d).Write(ref h), HtmlWriterTests.Texts(Words));

    private static string Sheet(DeskUpdates d) => HtmlWriterTests.Render((ref Html h) => new DeskUpdatesSheet(d).Write(ref h), HtmlWriterTests.Texts(Words));

    [Fact]
    public void The_key_shows_the_number_of_waiting_updates_and_a_ring_only_while_one_runs()
    {
        Assert.Matches("<a[^>]* hidden", Key(new DeskUpdates("machines", "/machines", 0)));
        var ready = Key(new DeskUpdates("machines", "/machines", 8));
        Assert.DoesNotMatch("<a[^>]* hidden", ready);
        Assert.Contains(">8<", ready);
        Assert.Matches("du-ring dial-p-0\"[^>]* hidden", ready);
        var runs = Key(new DeskUpdates("machines", "/machines", 8) { Running = 0.42 });
        Assert.Contains("du-ring dial-p-42\"", runs);
        Assert.DoesNotMatch("du-ring dial-p-42\"[^>]* hidden", runs);
    }

    [Fact]
    public void The_sheet_is_hidden_until_the_desk_itself_is_updated_and_marks_the_step_it_is_at()
    {
        Assert.Matches("class=\"du-sheet\"[^>]* hidden", Sheet(new DeskUpdates("machines", "/machines", 1)));
        var html = Sheet(new DeskUpdates("machines", "/machines", 1) { Self = new DeskSelfUpdate("1.0.1", "1.0.2", 2, 0.5) });
        Assert.DoesNotMatch("class=\"du-sheet\"[^>]* hidden", html);
        Assert.Equal(2, html.Split("<li class=\"ok\"").Length - 1);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"run\""));
        Assert.Contains("dial-p-50", html);
    }

    [Theory]
    [InlineData("/updates/self", true)]
    [InlineData("https://agent.example.com/state", false)]
    [InlineData("//agent.example.com/state", false)]
    public void The_script_is_given_an_address_of_this_server_only(string poll, bool given) =>
        Assert.Equal(given, Sheet(new DeskUpdates("machines", "/machines", 1, poll)).Contains("data-poll"));

    [Fact]
    public async Task What_the_script_takes_from_the_answer_is_checked_in_node()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-updates-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "DeskUpdates.mjs"), Repo.Read("src", "Base.Ui", "Components", "DeskUpdates", "DeskUpdates.js").Replace("import { readPage } from './page-read.js';", ""));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "desk-updates.test.mjs"), Path.Combine(dir.FullName, "desk-updates.test.mjs"));
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node!, ["--test", "desk-updates.test.mjs"]) { RedirectStandardOutput = true, WorkingDirectory = dir.FullName })!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, output);
        }
        finally { dir.Delete(true); }
    }
}
