using Base.Ui;

namespace Base.Tests;

/// <summary>DayLead: the words of DayLabel in a span with a class that holds the width.</summary>
public class DayLeadTests
{
    [Fact]
    public void Today_and_yesterday_are_words_in_a_day_lead_span()
    {
        var today = new DateOnly(2026, 1, 5);
        string Render(DateOnly d) => HtmlWriterTests.Render((ref Html h) => new DayLead(d, today).Write(ref h), HtmlWriterTests.Texts(("day.today", "Today"), ("day.yesterday", "Yesterday")));
        Assert.Equal("<span class=\"day-word\">Today</span>", Render(today));
        Assert.Equal("<span class=\"day-word\">Yesterday</span>", Render(today.AddDays(-1)));
    }

    [Fact]
    public void A_label_with_its_date_says_the_day_after_the_word_and_a_far_day_stays_as_it_was()
    {
        var today = new DateOnly(2026, 12, 24);
        string Say(DateOnly d, bool date) => HtmlWriterTests.Render((ref Html h) => DayLabel.Write(ref h, d, today, date), HtmlWriterTests.Texts(("day.today", "Today"), ("day.yesterday", "Yesterday"), ("day.tomorrow", "Tomorrow")));
        Assert.Equal("Today", Say(today, false));
        Assert.StartsWith("Today, ", Say(today, true));
        Assert.Contains("24", Say(today, true));
        Assert.Contains("23", Say(today.AddDays(-1), true));
        Assert.Contains("25", Say(today.AddDays(1), true));
        Assert.Equal(Say(today.AddDays(-4), false), Say(today.AddDays(-4), true));
    }
}
