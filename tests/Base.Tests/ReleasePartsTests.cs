using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The calendar of releases (<see cref="ReleaseHours"/>, <see cref="ReleaseDay"/>, <see cref="ReleaseMonthBoard"/>, the one <see cref="ReleaseCard"/>): the order, the rows, "+n more", the line of now; not how it looks.</summary>
public class ReleasePartsTests
{
    private static readonly (string, string)[] Words =
    [
        ("releases.more", "+{n} more"), ("month.more", "+{n}"), ("releases.during", "During"), ("releases.now", "Now {time}"), ("releases.untimed", "no time"), ("releases.day_name", "{weekday} {day} {month}"), ("releases.day_today", "Today {weekday} {day} {month}"),
        ("releases.list_today", "Today {weekday}"), ("releases.day_tomorrow", "Tomorrow {weekday} {day} {month}"), ("releases.none_day", "No day"), ("releases.none_week", "No week"), ("releases.none_month", "No month"), ("releases.week_label", "Week"), ("releases.count.one", "{n} release"), ("releases.count.other", "{n} releases"),
        ("media.avail.have", "Here"), ("media.state.have", "Here"),
        .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i)), .. Enumerable.Range(0, 7).Select(i => ("day.wd." + i, "W" + i)), .. Enumerable.Range(1, 12).Select(i => ("day.mon." + i, "M" + i)),
    ];

    private static readonly DateOnly Monday = new(2026, 12, 21);

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(Words));
    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static ReleaseCard Card(string title, int? hour = null, int minute = 0) => new(title, "/t/" + title) { Time = hour is { } h ? new TimeOnly(h, minute) : null, Line = "S1", State = MediaAvailability.Have };
    private static ReleaseDate Date(DateOnly day, params ReleaseCard[] cards) => new(day, cards) { Href = "/day/" + day.Day, PickHref = "/pick/" + day.Day };
    private static ReleaseDate[] Week(params (int Day, ReleaseCard Card)[] cards) => [.. Enumerable.Range(0, 7).Select(i => Date(Monday.AddDays(i), [.. cards.Where(c => c.Day == i).Select(c => c.Card)]))];

    // the board alone, without the phone's strip and day after it
    private static string Board(ReleaseDate[] week) { var html = Render(new ReleaseHours(week, Monday, Monday)); return html[..html.IndexOf("rc-phone", StringComparison.Ordinal)]; }

    [Fact]
    public void Without_a_time_stands_first_then_by_the_time_everywhere()
    {
        var day = Date(Monday, Card("Late", 19, 30), Card("Early", 9), Card("None1"), Card("Middle", 12), Card("None2"));
        var html = Render(new ReleaseDay(day, Monday.AddDays(3)));
        Assert.Matches("During.*None1.*None2.*<time>09:00</time>.*Early.*<time>12:00</time>.*Middle.*<time>19:30</time>.*Late", html);
        var board = Board([day, .. Week()[1..]]);
        Assert.Matches("no time.*None1.*None2.*09:00.*Early.*12:00.*Middle.*19:00.*Late", board);
    }

    [Fact]
    public void The_same_hour_is_the_same_row_on_every_day()
    {
        var board = Board(Week((0, Card("A", 16)), (4, Card("B", 16, 30)), (2, Card("C", 18))));
        Assert.Contains("rc-wo rc-n4", board);                                                  // the head, two hours and the rest
        Assert.Matches("rc-ze rc-c2 rc-r2\"><a class=\"rc-card\" href=\"/t/A\"", board);
        Assert.Matches("rc-ze rc-c6 rc-r2\"><a class=\"rc-card\" href=\"/t/B\"", board);
        Assert.Matches("rc-ze rc-c4 rc-r3\"><a class=\"rc-card\" href=\"/t/C\"", board);
        Assert.Equal(1, Count(board, ">16:00</div>"));
        Assert.DoesNotContain("no time", board);
        Assert.Contains("No week", Board(Week()));
    }

    [Fact]
    public void A_cell_shows_three_cards_or_two_and_how_many_more_open_the_day()
    {
        var three = Board(Week([.. Enumerable.Range(1, 3).Select(i => (1, Card("T" + i, 17, i)))]));
        Assert.Equal(3, Count(three, "class=\"rc-card\"")); Assert.DoesNotContain("rc-more", three);
        var five = Board(Week([.. Enumerable.Range(1, 5).Select(i => (1, Card("T" + i, 17, i)))]));
        Assert.Equal(2, Count(five, "class=\"rc-card\"")); Assert.Contains("<a class=\"rc-more\" href=\"/day/22\">+3 more</a>", five);
    }

    [Fact]
    public void The_line_of_now_stands_before_the_next_release_or_at_the_end_and_only_today()
    {
        var day = Date(Monday, Card("A", 15), Card("B", 19));
        var html = Render(new ReleaseDay(day, Monday) { Now = new(17, 5) });
        Assert.Matches("15:00</time>.*/t/A.*Now 17:05.*<time>19:00", html); Assert.Equal(1, Count(html, "Now 17:05"));
        Assert.Matches("/t/B.*</div><div class=\"rc-now\">Now 20:00</div></section>", Render(new ReleaseDay(day, Monday) { Now = new(20, 0) }));
        Assert.DoesNotContain("rc-now", Render(new ReleaseDay(day, Monday.AddDays(1)) { Now = new(17, 5) }));
        Assert.Contains("Today W1 21 M12", html);
        Assert.Contains("rc-few", html);
        Assert.DoesNotContain("rc-few", Render(new ReleaseDay(Date(Monday, [.. Enumerable.Range(1, ReleaseDay.Few + 1).Select(i => Card("T" + i))]), Monday)));
        Assert.Contains("Tomorrow W1 21 M12", Render(new ReleaseDay(day, Monday.AddDays(-1))));
    }

    [Fact]
    public void A_month_shows_three_tiles_a_day_and_counts_the_rest()
    {
        var month = Enumerable.Range(0, 31).Select(i => new DateOnly(2026, 12, 1).AddDays(i)).Select(d => d.Day == 4 ? Date(d, [.. Enumerable.Range(1, 5).Select(i => Card("T" + i, 10 + i))]) : Date(d)).ToArray();
        var html = Render(new ReleaseMonthBoard(month, Monday, month[3].Day));
        Assert.Equal(3, Count(html, "class=\"rc-tz\""));
        Assert.Contains("<small>+2 more</small>", html); Assert.Contains("rc-pick rc-q4", html); Assert.Contains("<small aria-hidden=\"true\">5</small>", html);
        Assert.Contains("rc-ta rc-c2", html);                                                     // 1 December 2026 is a Tuesday
        Assert.Contains("href=\"/day/4\"", html); Assert.Equal(5, Count(html, "class=\"rc-card\""));       // on a phone every release, below the board
        Assert.Equal(31, Count(html, "href=\"#day-2026-12-04\"")); Assert.Equal(1, Count(html, "id=\"day-2026-12-04\""));       // an empty day leads to the next with a release, after the last one back to it
        Assert.DoesNotContain("No month", html);
        var depths = Render(new ReleaseMonthBoard([Date(month[0].Day, [.. Enumerable.Range(1, 8).Select(i => Card("A" + i))]), Date(month[1].Day, Card("B")), Date(month[2].Day, Card("C"), Card("D"), Card("E"))], Monday, Monday));
        Assert.Matches("rc-q4.*rc-q1.*rc-q2", depths);                                            // against the fullest day
        Assert.Contains("No month", Render(new ReleaseMonthBoard([.. month.Select(d => Date(d.Day))], Monday, month[0].Day)));
    }

    [Fact]
    public void One_card_part_is_used_by_week_day_and_phone_and_every_text_is_escaped()
    {
        var card = new ReleaseCard("<b>\"x\"&", "/t/1?a=1&b=2") { Line = "<i>", Image = "/c?x=<", Time = new(10, 0), State = MediaAvailability.Have };
        var week = Render(new ReleaseHours([Date(Monday, card), .. Week()[1..]], Monday, Monday));
        var day = Render(new ReleaseDay(Date(Monday, card), Monday) { Week = Week() });
        var month = Render(new ReleaseMonthBoard([Date(Monday, card)], Monday, Monday));
        Assert.Equal(2 * (1 + Week()[1..].Sum(d => d.Releases.Count)), Count(week, "class=\"rc-card\"")); Assert.Equal(1, Count(day, "class=\"rc-card\"")); Assert.Equal(1, Count(month, "class=\"rc-card\""));
        Assert.Matches("class=\"rc-tz\".*?rc-name.*?rc-sign.*?rc-time\">10:00.*?rc-line\">&lt;i&gt;.*?</a>", month);       // the month's tile says what the card says
        foreach (var html in new[] { week, day, month, Render(card) })
        {
            Assert.DoesNotContain("<b>\"x", html); Assert.DoesNotContain("<i>", html); Assert.DoesNotContain("x=<", html); Assert.DoesNotContain("style=", html);
            Assert.Contains("&lt;b&gt;", html);
        }
    }
}
