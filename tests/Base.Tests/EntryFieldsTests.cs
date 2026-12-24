using Base.Ui;

namespace Base.Tests;

/// <summary>The fields of a short entry (decision 1039): a score is one posted number, read with a comma and a point, the average is the same on the server and in the script, and what a person named is only text.</summary>
public class EntryFieldsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(("x.score", "Score"), ("x.lists", "Lists"), ("x.box", "Private"), ("score.average", "Average"), ("score.own", "set by you"), ("score.take_average", "Take the average again")));

    [Fact]
    public void A_score_posts_one_number_and_its_slider_has_no_name()
    {
        var html = Render(new ScoreField("s0", "x.score", FormState.Empty, 10, 0.1m, 7.5m) { Label = "Story <b>", Pull = 0.5m });
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, " name=\""));
        Assert.Contains("Story &lt;b&gt;", html);
        Assert.Contains("type=\"range\" min=\"0\" max=\"10\" step=\"0.5\" value=\"7.5\"", html);
        Assert.Contains("pt-7 po-5", html);
    }

    [Fact]
    public void The_total_says_whether_it_is_the_average_or_set_by_the_person()
    {
        string Total(bool own) => Render(new ScoreField("total", "x.score", FormState.Empty, 10, 0.1m, 8.2m) { OwnName = "own", Own = own });
        Assert.Contains("name=\"own\" value=\"0\"", Total(false));
        Assert.Matches("data-score-auto=\"\"[^>]* hidden", Total(false));
        Assert.Contains("name=\"own\" value=\"1\"", Total(true));
        Assert.Matches("data-score-mean=\"\"[^>]* hidden", Total(true));
        Assert.DoesNotContain("type=\"range\"", Total(true));
    }

    [Fact]
    public void Every_part_closes_what_it_opens()
    {
        var html = Render(new ScoreSet(new EntryLayout(new EntryGrid(new ScoreField("t", "x.score", FormState.Empty, 10, 0.1m, null) { OwnName = "own" }, new ScoreField("s", "x.score", FormState.Empty, 10, 0.1m, null)) { OnPhone = [1, 0] },
            new Text("n"), new Text("s"), new EntryChecks("x.lists", new FormCheck("c", "x.box", FormState.Empty)), new EntryFoot(new Text("w"), new Text("k")))));
        foreach (var tag in new[] { "div", "span", "p", "label", "button", "b-scores" })
            Assert.Equal(System.Text.RegularExpressions.Regex.Count(html, $"<{tag}[ >]"), System.Text.RegularExpressions.Regex.Count(html, $"</{tag}>"));
    }

    [Theory]
    [InlineData("8,2", 8.2)]
    [InlineData("8.2", 8.2)]
    [InlineData(" 10 ", 10.0)]
    public void A_typed_score_is_read_with_a_comma_and_a_point(string raw, double score)
    {
        Assert.True(ScoreField.TryRead(raw, 10, 0.1m, out var read));
        Assert.Equal((decimal)score, read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData(null)]
    public void None_and_zero_are_no_score(string? raw)
    {
        Assert.True(ScoreField.TryRead(raw, 10, 0.1m, out var read));
        Assert.Null(read);
    }

    [Theory]
    [InlineData("10,1")]
    [InlineData("-1")]
    [InlineData("8,25")]
    [InlineData("1.000,5")]
    [InlineData("1e1")]
    [InlineData("eight")]
    [InlineData("0.00000000000000000000001")]
    public void What_is_no_score_of_the_scale_is_refused(string raw) => Assert.False(ScoreField.TryRead(raw, 10, 0.1m, out _));

    [Fact]
    public void The_average_leaves_out_what_is_not_rated()
    {
        Assert.Equal(8.2m, ScoreField.Average([8, 7.5m, null, 9], 0.1m));
        Assert.Equal(6.7m, ScoreField.Average([6.65m], 0.1m));
        Assert.Null(ScoreField.Average([null, 0], 0.1m));
    }

    [Fact]
    public void On_a_phone_the_fields_can_stand_in_another_order()
    {
        var html = Render(new EntryGrid(new Text("a"), new Text("b"), new Text("c")) { OnPhone = [0, 2, 1] });
        Assert.Contains("class=\"entry-cell at-1\">a", html);
        Assert.Contains("class=\"entry-cell at-3\">b", html);
        Assert.Contains("class=\"entry-cell at-2\">c", html);
        Assert.DoesNotContain("entry-cell", Render(new EntryGrid(new Text("a"))));
    }

    [Fact]
    public async Task The_script_reads_writes_and_averages_like_the_server()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-entry-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "EntryFields", "EntryFields.js"), Path.Combine(dir.FullName, "EntryFields.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "entry-fields.test.mjs"), Path.Combine(dir.FullName, "entry-fields.test.mjs"));
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node!, ["--test", "entry-fields.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName })!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
