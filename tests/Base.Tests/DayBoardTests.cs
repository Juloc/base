using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The days of a week (DayBoard, decision 934): what it writes, not how it looks.</summary>
public class DayBoardTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(["de", "en", "id"], typeof(Page).Assembly, typeof(Catalogue).Assembly);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly Monday = new(2026, 11, 16);

    // 23:30 on Monday in UTC is already Tuesday in Berlin
    private static readonly DateTimeOffset Late = new(2026, 11, 16, 23, 30, 0, TimeSpan.Zero);

    private static string Render(DayBoard board, string language = "en", TimeZoneInfo? zone = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "tok", null, null, new FormatContext(zone ?? TimeZoneInfo.Utc, Late));
        board.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static BoardItem Item(string title = "Song", string? href = "/i") => new("volume", "cat-3", title, "line", href);

    private static BoardDay Day(int offset, params BoardGroup[] groups) => new(Monday.AddDays(offset), groups) { Href = "/day/" + offset };

    private static BoardDay[] Week(int n) => [.. Enumerable.Range(0, n).Select(i => Day(i, new BoardGroup("Circle", [Item("Entry " + i)]) { Numbered = true }))];

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    public void The_days_are_folding_trays_with_one_column_each(int n)
    {
        var html = Render(new DayBoard(Week(n)));
        Assert.Contains($"class=\"dboard db-n{n}\"", html);
        Assert.Equal(n, Count(html, "<details class=\"db-day"));
        Assert.Equal(n, Count(html, "<summary class=\"db-head\">"));
        Assert.Equal(1, Count(html, "<details [^>]* open"));
    }

    [Fact]
    public void Today_and_the_days_that_are_over_follow_the_persons_zone()
    {
        var utc = Render(new DayBoard(Week(3)));
        Assert.Matches("<details class=\"db-day today\" open[^>]*>.*?Mon <b>16</b>", utc);
        Assert.Equal(0, Count(utc, "db-day past"));
        var berlin = Render(new DayBoard(Week(3)), zone: Berlin);
        Assert.Matches("<details class=\"db-day today\" open[^>]*>.{0,200}?Tue <b>17</b>", berlin);
        Assert.Equal(1, Count(berlin, "db-day past"));
        Assert.Contains("badge", berlin);
        Assert.Contains("#clock", berlin);
    }

    [Fact]
    public void A_fixed_today_wins_over_the_clock()
    {
        var html = Render(new DayBoard([Week(2)[0] with { Today = false }, Week(2)[1] with { Today = true }]));
        Assert.Equal(1, Count(html, "db-day today"));
        Assert.Equal(1, Count(html, "db-day past"));
    }

    [Theory]
    [InlineData("de", "Mo.", "Nichts geplant", "Heute", "Tag 2 von 3")]
    [InlineData("en", "Mon", "Nothing planned", "Today", "Day 2 of 3")]
    [InlineData("id", "Sen", "Belum ada rencana", "Hari ini", "Hari 2 dari 3")]
    public void Day_names_and_words_are_in_the_persons_language(string language, string monday, string empty, string today, string part)
    {
        var html = Render(new DayBoard([Day(0), Day(1, new BoardGroup(null, [Item() with { Part = new BoardPart(2, 3) }]))]), language);
        Assert.Contains($"<time datetime=\"2026-11-16\">{monday} <b>16</b>", html);
        Assert.Contains(empty, html);
        Assert.Contains(today, html);
        Assert.Contains(part, html);
    }

    [Fact]
    public void Only_the_later_days_of_a_long_entry_say_which_day_they_are()
    {
        var html = Render(new DayBoard([Day(0, new BoardGroup(null, [Item() with { Part = new BoardPart(1, 3) }]))]));
        Assert.DoesNotContain("db-part", html);
    }

    [Fact]
    public void Every_value_of_the_data_is_encoded()
    {
        var group = new BoardGroup("<g>", [new BoardItem("volume", "c\"at", "<t>", "<l>", "/a?x=1&y=\"2\"")]) { AddHref = "/add?<", AddLabel = "<add>" };
        foreach (var focus in new DateOnly?[] { null, Monday, Monday.AddDays(1) })
        {
            var html = Render(new DayBoard([Day(0, group), Day(1)]) { Focus = focus });
            foreach (var raw in new[] { "<g>", "<t>", "<l>", "<add>", "c\"at", "\"2\"" }) Assert.DoesNotContain(raw, html);
            Assert.Contains("&lt;t&gt;", html);
        }
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("//example.com/x")]
    public void An_address_with_a_refused_scheme_is_refused(string bad)
    {
        BoardDay[] weeks =
        [
            Day(0) with { Href = bad },
            Day(0, new BoardGroup(null, [Item(href: bad)])),
            Day(0, new BoardGroup(null, []) { AddHref = bad }),
        ];
        foreach (var day in weeks) Assert.Throws<ArgumentException>(() => Render(new DayBoard([day])));
        Assert.Throws<ArgumentException>(() => Render(new DayBoard([Day(0), Day(1) with { Href = bad }]) { Focus = Monday }));
    }

    [Theory]
    [InlineData("https://example.com/a.jpg")]
    [InlineData("//example.com/a.jpg")]
    [InlineData("/a/../b.jpg")]
    public void A_picture_is_a_path_of_this_server(string bad) =>
        Assert.Throws<ArgumentException>(() => Render(new DayBoard([Day(0, new BoardGroup(null, [Item() with { Picture = bad }]))])));

    [Fact]
    public void A_picture_stands_instead_of_the_icon()
    {
        var html = Render(new DayBoard([Day(0, new BoardGroup(null, [Item() with { Picture = "/p/1.jpg" }]))]));
        Assert.Contains("src=\"/p/1.jpg\"", html);
        Assert.DoesNotContain("#volume", html);
    }

    [Fact]
    public void A_group_with_an_address_has_a_plus_and_an_empty_one_without_it_is_left_out()
    {
        var html = Render(new DayBoard([Day(0,
            new BoardGroup("Lunch", []) { AddHref = "/add/lunch" },
            new BoardGroup("Dinner", [Item()]) { AddHref = "/add/dinner", AddLabel = "Add a dinner" },
            new BoardGroup("Snack", []))]));
        Assert.Matches("<a class=\"db-add empty\" href=\"/add/lunch\">.*?Add Lunch Mon 16 Nov</span></a>", html);
        Assert.Matches("<a class=\"db-add\" href=\"/add/dinner\">.*?>Add a dinner</span></a>", html);
        Assert.DoesNotContain("Snack", html);
        Assert.DoesNotContain("Nothing planned", html);
    }

    [Fact]
    public void Without_a_focus_nothing_is_numbered()
    {
        var html = Render(new DayBoard(Week(5)));
        Assert.DoesNotContain("<ol", html);
        Assert.DoesNotContain("db-focus", html);
        Assert.DoesNotContain("db-focus", Render(new DayBoard(Week(5)) { Focus = Monday.AddDays(20) }));
    }

    [Fact]
    public void The_focused_day_is_large_and_numbered_and_the_others_stand_as_rows_and_as_trays()
    {
        var html = Render(new DayBoard(Week(5)) { Focus = Monday.AddDays(1) });
        Assert.Equal(1, Count(html, "db-large"));
        Assert.Equal(1, Count(html, "<ol "));
        Assert.Contains("<span class=\"db-n\" aria-hidden=\"true\">1</span>", html);
        Assert.Equal(4, Count(html, "<a class=\"db-row"));
        Assert.Equal(4, Count(html, "<section class=\"db-day( today| past)?\">"));
        Assert.DoesNotContain("<details", html);
    }

    [Fact]
    public void A_row_has_the_first_group_in_one_line_and_the_rest_in_the_next()
    {
        var other = Day(1, new BoardGroup("A", []), new BoardGroup("B", [Item("one"), Item("two")]), new BoardGroup("C", [Item("three")]), new BoardGroup("D", [Item("four")]));
        var html = Render(new DayBoard([Day(0), other]) { Focus = Monday });
        Assert.Contains("<span class=\"db-line\">one · two</span> <span class=\"db-line\">three · four</span>", html);
    }
}
