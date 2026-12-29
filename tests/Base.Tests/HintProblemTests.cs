using Base.Ui;

namespace Base.Tests;

/// <summary>A message to the next page that something did not work (decision 1128): it travels in the hint cookie like a good one, is read back as a problem and never wears the check.</summary>
public class HintProblemTests
{
    private static string Render(HintData? data) => HtmlWriterTests.Render((ref Html h) => Hint.Of(data).Write(ref h), HtmlWriterTests.Texts(("x.kept", "{n} files stay"), ("x.done", "Done"), ("toast.region", "Messages"), ("common.close", "Close"), ("x.look", "Look")));

    [Fact]
    public void A_problem_travels_and_is_read_back_with_its_numbers_and_its_link()
    {
        var read = HintCookie.Decode(HintCookie.Encode("x.kept", [("n", 3)], new HintAction("/files", "x.look"), null, problem: true));
        Assert.True(read!.Problem);
        Assert.Equal("x.kept", read.Key);
        Assert.Equal(("n", 3), Assert.Single(read.Values));
        Assert.Equal("/files", read.Action!.Value.Href);
        Assert.False(HintCookie.Decode(HintCookie.Encode("x.done", [], null))!.Problem);
    }

    [Fact]
    public void A_problem_is_an_alert_that_stays_until_it_is_closed()
    {
        var html = Render(HintCookie.Decode(HintCookie.Encode("x.kept", [("n", 3)], null, null, problem: true)));
        Assert.Contains("class=\"toast danger hint\" role=\"alert\"", html);
        Assert.Contains("3 files stay", html);
        Assert.Contains("toast-close", html);
        Assert.DoesNotContain("toast-ring", html);
        Assert.Contains("class=\"toast ok hint\" role=\"status\"", Render(HintCookie.Decode("x.done")));
    }

    [Theory]
    [InlineData("!")]
    [InlineData("!|n=3")]
    [InlineData("!x.unknown")]
    public void A_cookie_that_was_changed_shows_nothing(string raw) => Assert.Equal("", Render(HintCookie.Decode(raw)));

    [Fact]
    public void The_mark_is_no_part_of_a_key_and_the_way_stays_on_this_server()
    {
        Assert.Throws<ArgumentException>(() => HintCookie.Encode("!x.kept", [], null));
        Assert.Throws<ArgumentException>(() => PageResult.Problem("https://example.com/", "x.kept"));
    }
}
