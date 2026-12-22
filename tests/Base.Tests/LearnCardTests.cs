using Base.Core;
using Base.Ui;

namespace Base.Tests;

/// <summary>The words of a span, and the learning card with its rating buttons (lifted from Kata).</summary>
public class LearnCardTests
{
    private static string Render(IComponent c) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
            ("learncard.again", "Again"), ("learncard.hard", "Hard"), ("learncard.good", "Good"), ("learncard.easy", "Easy"), ("learncard.reveal", "Show answer"),
            ("learncard.in_soon", "soon"), ("learncard.in_minutes_one", "in 1 minute"), ("learncard.in_days", "in {n} days"), ("t.front", "Front"), ("t.back", "Back")));

    [Theory]
    [InlineData(0, "learncard.in_soon", 0)]
    [InlineData(10, "learncard.in_minutes", 10)]
    [InlineData(1, "learncard.in_minutes_one", 1)]
    [InlineData(180, "learncard.in_hours", 3)]
    [InlineData(60, "learncard.in_hours_one", 1)]
    [InlineData(1440, "learncard.in_days_one", 1)]
    [InlineData(2880, "learncard.in_days", 2)]
    [InlineData(43200, "learncard.in_months_one", 1)]
    [InlineData(43200 * 3, "learncard.in_months", 3)]
    [InlineData(525600, "learncard.in_years_one", 1)]
    [InlineData(525600 * 2, "learncard.in_years", 2)]
    public void Words_fit_the_span(int minutes, string key, int n) =>
        Assert.Equal((key, n), IntervalText.Of(TimeSpan.FromMinutes(minutes)));

    private static RateButtons Four() => new("/learn",
        new RateChoice(Rating.Again, TimeSpan.FromMinutes(1)), new RateChoice(Rating.Hard, TimeSpan.FromDays(2)),
        new RateChoice(Rating.Good, TimeSpan.FromDays(5)), new RateChoice(Rating.Easy, TimeSpan.FromDays(12))) { Fields = [("card", "42")] };

    [Fact]
    public void Rating_buttons_post_their_value_and_Good_is_the_main_one_with_the_focus()
    {
        var html = Render(Four());
        Assert.Equal(4, html.Split("<button").Length - 1);
        foreach (var v in new[] { "again", "hard", "good", "easy" }) Assert.Contains($"name=\"rating\" value=\"{v}\"", html);
        Assert.Contains("learn-rate c4", html);
        Assert.Contains("action=\"/learn\"", html);
        Assert.Contains("name=\"card\" value=\"42\"", html);
        Assert.Contains("in 1 minute", html);
        Assert.Contains("in 5 days", html);
        var before = html[..html.IndexOf("value=\"good\"", StringComparison.Ordinal)];
        var start = before.LastIndexOf("<button", StringComparison.Ordinal);
        var tag = html[start..html.IndexOf('>', start)];
        Assert.Contains("class=\"btn go lg\"", tag); Assert.Contains("autofocus", tag);
        Assert.Equal(1, html.Split("autofocus").Length - 1);
    }

    [Fact]
    public void A_rating_form_has_one_to_four_buttons_each_rating_once()
    {
        Assert.Throws<ArgumentException>(() => Render(new RateButtons("/learn")));
        Assert.Throws<ArgumentException>(() => Render(new RateButtons("/learn", new RateChoice(Rating.Good, TimeSpan.Zero), new RateChoice(Rating.Good, TimeSpan.Zero))));
        Assert.Contains("learn-rate c3", Render(new RateButtons("/learn", new RateChoice(Rating.Hard, TimeSpan.Zero), new RateChoice(Rating.Good, TimeSpan.Zero), new RateChoice(Rating.Easy, TimeSpan.Zero))));
    }

    [Fact]
    public void The_back_and_the_rating_form_show_only_after_the_reveal_and_without_script()
    {
        var hidden = Render(new LearnCard(new T("t.front")) { Back = new T("t.back"), RevealHref = "/learn?show=1", Rate = Four() });
        Assert.Contains("Front", hidden); Assert.DoesNotContain("Back", hidden.Replace("Show answer", ""));
        Assert.Contains("href=\"/learn?show=1\"", hidden); Assert.DoesNotContain("name=\"rating\"", hidden);
        var shown = Render(new LearnCard(new T("t.front")) { Back = new T("t.back"), Revealed = true, Rate = Four() });
        Assert.Contains("Back", shown); Assert.Contains("name=\"rating\"", shown); Assert.DoesNotContain("learn?show", shown);
        Assert.Throws<InvalidOperationException>(() => Render(new LearnCard(new T("t.front")) { Back = new T("t.back") }));
    }
}
