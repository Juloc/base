using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The calendar of releases in days, weeks and months (<see cref="ReleaseBoard"/>, <see cref="ReleaseDayBoard"/>, <see cref="ReleaseMonth"/>): what is never lost ("+n" with the way to the day), not how it looks.</summary>
public class ReleaseBoardTests
{
    private static readonly (string, string)[] Words =
    [
        ("none", "Nothing"), ("releases.more", "+{n} more"), ("releases.untimed", "No time"), ("month.more", "+{n}"), ("month.entries.one", "{n} entry"), ("month.entries.other", "{n} entries"), ("l", "L"), ("strip.due.one", "{n} due"), ("strip.due.other", "{n} due"),
        ("media.avail.have", "Here"), ("media.state.have", "Here"), ("tiles", "Tiles"), ("list", "List"), ("calbar.label", "Bar"), ("calbar.today", "Today"), ("calbar.previous", "Back"), ("calbar.next", "On"), ("calbar.view", "Views"), ("calbar.form", "Form"),
        .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i)),
    ];

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(Words));
    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly Stretch Week = new("2026-12-21", "21–27 December 2026", "21–27 Dec", "/calendar") { Today = "2026-12-22" };
    private static ReleaseSlot Slot(int i) => new(new MediaCard("T" + i, "/t/" + i) { Id = "c-" + i, Mini = i > 1 }, i == 1 ? "17:30" : null);
    private static ReleaseBoardDay Day(DateOnly day, int releases) => new(day, "/day/" + day.Day, [.. Enumerable.Range(1, releases).Select(Slot)]);

    [Fact]
    public void A_week_is_one_stretch_and_a_full_day_says_for_every_cut_how_many_more_there_are()
    {
        var html = Render(new ReleaseBoard(Week, Monday.AddDays(1), [Day(Monday, 6), Day(Monday.AddDays(1), 1), Day(Monday.AddDays(2), 0)]) { NoneKey = "none" });
        Assert.Equal(1, Count(html, "data-key="));
        Assert.Contains("<section class=\"rb-day today\" id=\"d-2026-12-22\"", html); Assert.Contains("<section class=\"rb-day none\" id=\"d-2026-12-23\"", html);
        for (var shown = 2; shown < 6; shown++) Assert.Contains($"<a class=\"rb-more k{shown}\" href=\"/day/21\">+{6 - shown} more</a>", html);
        Assert.DoesNotContain("k6\"", html); Assert.DoesNotContain("href=\"/day/22\">+", html);                    // nothing is hidden where everything fits
        Assert.Equal(2, Count(html, "class=\"rb-time\"")); Assert.Equal(7, Count(html, "data-swap=\"c-"));
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void A_day_alone_shows_everything_and_can_part_it_by_the_time()
    {
        var plain = Render(new ReleaseDayBoard(Week, Monday, Day(Monday, 12)) { NoneKey = "none" });
        Assert.Equal(12, Count(plain, "class=\"rb-cell[ \"]")); Assert.DoesNotContain("rb-more", plain); Assert.Contains("rb-one today\" id=\"d-2026-12-21\"", plain);
        var parted = Render(new ReleaseDayBoard(Week, Monday, Day(Monday, 3)) { NoneKey = "none", Hours = [new("17:30", [Slot(1)]), new(null, [Slot(2), Slot(3)])] });
        Assert.Matches("rb-at\">17:30<.*rb-at words\">No time<", parted); Assert.Equal(3, Count(parted, "class=\"rb-cell[ \"]"));
    }

    [Fact]
    public void A_month_shows_some_covers_with_the_rest_as_a_number_and_a_list_shows_them_all()
    {
        ReleaseMonthDay[] days = [new(Monday, "/day/21", [.. Enumerable.Range(1, 6).Select(i => new ReleaseCover("T" + i, "/t/" + i, null, Time: "17:30", Unit: "S1"))])];
        var month = new Stretch("2026-12-01", "December 2026", "Dec 2026", "/m");
        var grid = Render(new ReleaseMonth(month, new(2026, 12, 1), Monday, days, ReleaseLook.Shelf, false) { NoneKey = "none" });
        Assert.Equal(31, Count(grid, "<section class=\"rb-box")); Assert.Contains("rb-box from-1", grid);               // the first of December 2026 is a Tuesday
        Assert.Equal(ReleaseMonth.Most(ReleaseLook.Shelf), Count(grid, "class=\"rb-cover\"")); Assert.Contains("m4\" href=\"/day/21\">+2</a>", grid);
        var list = Render(new ReleaseMonth(month, new(2026, 12, 1), Monday, days, ReleaseLook.Shelf, true) { NoneKey = "none" });
        Assert.Equal(6, Count(list, "class=\"rb-cover\"")); Assert.Equal(1, Count(list, "<section class=\"rb-line"));
        Assert.Contains("Nothing", Render(new ReleaseMonth(month, new(2026, 12, 1), Monday, [], ReleaseLook.Shelf, true) { NoneKey = "none" }));
    }

    [Fact]
    public void A_switch_of_icons_names_each_part_and_a_strip_can_count_in_numbers()
    {
        var bar = Render(new CalendarBar("/", "/b", "/n", "Long", "Short", null, "tiles") { Forms = [new("/t", "tiles", true, Ic.Grid), new("/l", "list", false, Ic.List)], PhoneSwipes = true });
        Assert.Contains("class=\"capsule icons swipe\"", bar); Assert.Contains("aria-label=\"List\" title=\"List\"", bar); Assert.DoesNotContain(">List<", bar);
        var strip = Render(new WeekStrip("l", [new StripDay(new DayHead(1, 21), 7, false, "/d#x"), new StripDay(new DayHead(2, 22))]) { Numbers = true });
        Assert.Equal(1, Count(strip, "class=\"badge count\">7<")); Assert.DoesNotContain("ws-dots", strip);
    }

    [Fact]
    public void A_view_can_stand_sideways_on_a_phone_and_take_the_wheel()
    {
        var html = Render(new Endless("cal", "l") { PhoneSideways = true, WheelSideways = true });
        Assert.Contains("endless down phone-x", html); Assert.Contains("data-axis=\"y\" data-phone-axis=\"x\" data-wheel", html);
    }
}
