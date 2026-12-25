using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The markup of the small month (decision 910).</summary>
public class MiniMonthTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("minimonth.label", "Month"), ("minimonth.previous", "Earlier"), ("minimonth.next", "Later"), ("year.busy", "has entries"),
        ("day.mon.11", "November"), ("day.mon.12", "December"), ("day.mon.1", "January"), ("day.mon.2", "February"),
        ("year.wd.1", "M"), ("year.wd.2", "T"), ("year.wd.3", "W"), ("year.wd.4", "T"), ("year.wd.5", "F"), ("year.wd.6", "S"), ("year.wd.7", "S")));

    private static MiniMonth Month() => new(new(2026, 12, 9), new(2026, 12, 23), d => "/d/" + d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "/p", "/n")
    { Shown = (new(2026, 12, 21), new(2026, 12, 27)), Dots = new HashSet<DateOnly> { new(2026, 12, 23), new(2026, 12, 2) } };

    [Fact]
    public void Every_day_and_arrow_is_a_link_and_the_weeks_are_whole()
    {
        var html = Render(Month());
        Assert.Contains("<b>December 2026</b>", html);
        Assert.Contains("href=\"/p\" aria-label=\"Earlier\"", html);
        Assert.Contains("href=\"/n\" aria-label=\"Later\"", html);
        Assert.Equal(42, Regex.Matches(html, "<a class=\"mm-d").Count);           // always six weeks: 30 November to 10 January
        Assert.Equal(7, Regex.Matches(html, "class=\"mm-w\"").Count);
        Assert.Contains("<a class=\"mm-d out\" href=\"/d/2026-11-30\">30<span class=\"sr-only\"> November</span></a>", html);
        Assert.DoesNotContain("<button", html);
    }

    [Fact]
    public void Today_the_shown_range_and_the_dots_are_marked()
    {
        var html = Render(Month());
        Assert.Contains("<a class=\"mm-d sel today marked\" aria-current=\"date\" href=\"/d/2026-12-23\">23<span class=\"sr-only\"> December (has entries)</span></a>", html);
        Assert.Equal(7, Regex.Matches(html, "class=\"mm-d sel").Count);
        Assert.Contains("class=\"mm-d marked\" href=\"/d/2026-12-02\"", html);
    }

    [Fact]
    public void The_ends_of_the_calendar_do_not_break_it()
    {
        Render(new MiniMonth(new(1, 1, 1), new(2026, 1, 1), _ => "/d", "/p", "/n") { FirstDay = DayOfWeek.Sunday });
        Render(new MiniMonth(new(9999, 12, 31), new(2026, 1, 1), _ => "/d", "/p", "/n"));
    }

    [Fact]
    public void Colours_of_a_day_are_up_to_three_dots_and_replace_the_one_dot()
    {
        var day = new DateOnly(2026, 12, 23);
        var html = Render(new MiniMonth(day, day, _ => "/d", "/p", "/n")
        { Dots = new HashSet<DateOnly> { day }, Colours = new Dictionary<DateOnly, IReadOnlyList<int>> { [day] = [0, 3, 12, 5], [new(2026, 12, 2)] = [] } });
        Assert.Contains("<span class=\"day-dots\" aria-hidden=\"true\"><i class=\"cat-0\"></i><i class=\"cat-3\"></i><i class=\"cat-2\"></i></span>", html);
        Assert.DoesNotContain("marked", html);
        Assert.Contains("(has entries)", html);
    }
}
