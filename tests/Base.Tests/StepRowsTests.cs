using Base.Ui;

namespace Base.Tests;

/// <summary>Numbered steps (StepRows, decision 913): what folds, the numbers, the states and the encoded words.</summary>
public class StepRowsTests
{
    private static string Render(IComponent c) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(("steprows.done", "{n} done"), ("steps.done", "(done)")));

    private static StepState[] States(string s) => [.. s.Select(c => c == 'd' ? StepState.Done : c == 'n' ? StepState.Now : StepState.Open)];

    [Theory]
    [InlineData("", 0)]
    [InlineData("ddn", 0)]
    [InlineData("dddn", 3)]
    [InlineData("dddddno", 5)]
    [InlineData("ddod", 0)]
    [InlineData("oddd", 0)]
    [InlineData("dddd", 0)]
    public void Three_or_more_leading_done_steps_fold_when_something_is_left(string states, int fold) =>
        Assert.Equal(fold, StepRows.FoldCount(States(states)));

    [Fact]
    public void A_folded_list_numbers_on_and_writes_words_encoded()
    {
        var html = Render(new StepRows(
            new StepRow(StepState.Done, "a"), new StepRow(StepState.Done, "b"), new StepRow(StepState.Done, "c"),
            new StepRow(StepState.Now, "<x>") { Sub = "a & b", Href = "/s", EndText = "6 min" }) { FoldDone = true, StartAt = 8 });
        Assert.Contains("3 done", html);
        Assert.Contains("class=\"step-fold\"", html);
        Assert.Contains("&lt;x&gt;", html); Assert.Contains("a &amp; b", html); Assert.DoesNotContain("<x>", html);
        Assert.Contains(">11</span>", html);
        Assert.Contains("class=\"row step-row is-now\" href=\"/s\" aria-current=\"step\"", html);
        Assert.Equal(3, html.Split("(done)").Length - 1);
        Assert.Equal(2, html.Split("<ol").Length - 1);
    }

    [Fact]
    public void A_row_is_a_link_or_has_an_action()
    {
        Assert.Throws<InvalidOperationException>(() => Render(new StepRows(new StepRow(StepState.Open, "a") { Href = "/a", Action = new Text("b") })));
        Assert.DoesNotContain("step-fold", Render(new StepRows(new StepRow(StepState.Open, "a"))));
    }
}
