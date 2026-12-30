using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The calendar of releases (<see cref="ReleaseHours"/>, <see cref="ReleaseDay"/>, <see cref="ReleaseMonthBoard"/>, the one <see cref="ReleaseCard"/>): the order, the rows, "+n more", the line of now; not how it looks.</summary>
public class ReleasePartsTests
{
    private static readonly (string, string)[] Words =
    [
        ("releases.more", "+{n} more"), ("month.more", "+{n}"), ("releases.now", "Now {time}"), ("releases.untimed", "no time"), ("releases.day_name", "{weekday} {day} {month}"), ("releases.day_today", "Today {weekday} {day} {month}"),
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
    private static string Board(ReleaseDate[] week) { var html = Render(new ReleaseHours(week, Monday, Monday)); return html[..html.IndexOf("rk-phone", StringComparison.Ordinal)]; }

    [Fact]
    public void Without_a_time_stands_first_then_by_the_time_everywhere()
    {
        var day = Date(Monday, Card("Late", 19, 30), Card("Early", 9), Card("None1"), Card("Middle", 12), Card("None2"));
        var html = Render(new ReleaseDay(day, Monday.AddDays(3)));
        Assert.Matches("no time.*None1.*None2.*<h3>09:00</h3>.*Early.*<h3>12:00</h3>.*Middle.*<h3>18:00</h3>.*Late", html);
        var board = Board([day, .. Week()[1..]]);
        Assert.Matches("no time.*None1.*None2.*09:00.*Early.*12:00.*Middle.*19:00.*Late", board);
    }

    [Fact]
    public void The_same_hour_is_the_same_row_on_every_day()
    {
        var board = Board(Week((0, Card("A", 16)), (4, Card("B", 16, 30)), (2, Card("C", 18))));
        Assert.Contains("rk-wo rk-n4", board);                                                  // the head, two hours and the rest
        Assert.Matches("rk-ze rk-c2 rk-r2\"><a class=\"rk-card\" href=\"/t/A\"", board);
        Assert.Matches("rk-ze rk-c6 rk-r2\"><a class=\"rk-card\" href=\"/t/B\"", board);
        Assert.Matches("rk-ze rk-c4 rk-r3\"><a class=\"rk-card\" href=\"/t/C\"", board);
        Assert.Equal(1, Count(board, ">16:00</div>"));
        Assert.DoesNotContain("no time", board);
        Assert.Contains("No week", Board(Week()));
    }

    [Fact]
    public void A_cell_shows_three_cards_or_two_and_how_many_more_open_the_day()
    {
        var three = Board(Week([.. Enumerable.Range(1, 3).Select(i => (1, Card("T" + i, 17, i)))]));
        Assert.Equal(3, Count(three, "class=\"rk-card\"")); Assert.DoesNotContain("rk-more", three);
        var five = Board(Week([.. Enumerable.Range(1, 5).Select(i => (1, Card("T" + i, 17, i)))]));
        Assert.Equal(2, Count(five, "class=\"rk-card\"")); Assert.Contains("<a class=\"rk-more\" href=\"/day/22\">+3 more</a>", five);
    }

    [Fact]
    public void A_day_marks_the_time_of_now_only_today_and_has_the_same_rows_whatever_comes_out()
    {
        var day = Date(Monday, Card("A", 15), Card("B", 19));
        var html = Render(new ReleaseDay(day, Monday) { Now = new(17, 5) });
        Assert.Equal(7, Count(html, "<section class=\"rk-row")); Assert.Matches("class=\"rk-row now\"><h3>15:00 <small>Now 17:05</small></h3><div class=\"rk-cards\">.*/t/A.*<h3>18:00</h3>.*/t/B", html);
        Assert.DoesNotContain("Now", Render(new ReleaseDay(day, Monday.AddDays(1)) { Now = new(17, 5) }));
        Assert.Matches("rk-day today idle.*No day", Render(new ReleaseDay(Date(Monday), Monday)));
        Assert.Contains("Today W1 21 M12", html);
        Assert.Contains("Tomorrow W1 21 M12", Render(new ReleaseDay(day, Monday.AddDays(-1))));
    }

    [Fact]
    public void A_month_shows_three_tiles_a_day_and_counts_the_rest()
    {
        var month = Enumerable.Range(0, 31).Select(i => new DateOnly(2026, 12, 1).AddDays(i)).Select(d => d.Day == 4 ? Date(d, [.. Enumerable.Range(1, 5).Select(i => Card("T" + i, 10 + i))]) : Date(d)).ToArray();
        var html = Render(new ReleaseMonthBoard(month, Monday, month[3].Day));
        Assert.Equal(3, Count(html, "class=\"rk-tz\""));
        Assert.Contains("<small>+2 more</small>", html); Assert.Contains("rk-pick rk-q4", html); Assert.Contains("<small aria-hidden=\"true\">5</small>", html);
        Assert.Contains("rk-ta rk-c2", html);                                                     // 1 December 2026 is a Tuesday
        Assert.Contains("href=\"/day/4\"", html); Assert.Equal(5, Count(html, "class=\"rk-card\""));       // on a phone every release, below the board
        Assert.Equal(31, Count(html, "href=\"#day-2026-12-04\"")); Assert.Equal(1, Count(html, "id=\"day-2026-12-04\""));       // an empty day leads to the next with a release, after the last one back to it
        Assert.DoesNotContain("No month", html);
        var depths = Render(new ReleaseMonthBoard([Date(month[0].Day, [.. Enumerable.Range(1, 8).Select(i => Card("A" + i))]), Date(month[1].Day, Card("B")), Date(month[2].Day, Card("C"), Card("D"), Card("E"))], Monday, Monday));
        Assert.Matches("rk-q4.*rk-q1.*rk-q2", depths);                                            // against the fullest day
        Assert.Contains("No month", Render(new ReleaseMonthBoard([.. month.Select(d => Date(d.Day))], Monday, month[0].Day)));
    }

    [Fact]
    public void A_month_shows_the_neighbours_days_of_its_first_and_last_week_faint()
    {
        var days = Enumerable.Range(0, 35).Select(i => new DateOnly(2026, 11, 30).AddDays(i)).Select(d => d.Month == 12 ? Date(d) : Date(d, Card("N" + d.Day))).ToArray();
        var html = Render(new ReleaseMonthBoard(days, Monday, new(2026, 12, 14)));
        Assert.Equal(4, Count(html, "class=\"rk-ta other")); Assert.Equal(4, Count(html, "class=\"rk-tz\""));      // 30 November and 1 to 3 January, with what comes out
        Assert.Contains("rk-ta other rk-c1", html); Assert.Equal(1, Count(html, " rk-c"));                       // the first cell says its column, the others follow
        Assert.DoesNotContain("rk-under-day", html); Assert.DoesNotContain("rk-pick rk-q", html);               // the list of a phone and the strength of its keys are the month's own
        Assert.Contains("No month", html);
    }

    [Fact]
    public void One_card_part_is_used_by_week_day_and_phone_and_every_text_is_escaped()
    {
        var card = new ReleaseCard("<b>\"x\"&", "/t/1?a=1&b=2") { Line = "<i>", Image = "/c?x=<", Time = new(10, 0), State = MediaAvailability.Have };
        var week = Render(new ReleaseHours([Date(Monday, card), .. Week()[1..]], Monday, Monday));
        var day = Render(new ReleaseDay(Date(Monday, card), Monday));
        var month = Render(new ReleaseMonthBoard([Date(Monday, card)], Monday, Monday));
        Assert.Equal(2 * (1 + Week()[1..].Sum(d => d.Releases.Count)), Count(week, "class=\"rk-card\"")); Assert.Equal(1, Count(day, "class=\"rk-card\"")); Assert.Equal(1, Count(month, "class=\"rk-card\""));
        Assert.Matches("class=\"rk-tz\".*?rk-name.*?rk-sign.*?rk-time\">10:00.*?rk-line\">&lt;i&gt;.*?</a>", month);       // the month's tile says what the card says
        foreach (var html in new[] { week, day, month, Render(card) })
        {
            Assert.DoesNotContain("<b>\"x", html); Assert.DoesNotContain("<i>", html); Assert.DoesNotContain("x=<", html); Assert.DoesNotContain("style=", html);
            Assert.Contains("&lt;b&gt;", html);
        }
    }

    [Fact]
    public void ASearchedCalendarBeginsAtItsTop()
    {
        Assert.DoesNotContain("rk-from-top", Render(new ReleaseHours(Week(), Monday, Monday)));
        Assert.Contains("rk-from-top", Render(new ReleaseHours(Week(), Monday, Monday) { FromTop = true }));
        Assert.Contains("rk-from-top", Render(new ReleaseMonthBoard(Week(), Monday, Monday) { FromTop = true }));
    }
}
