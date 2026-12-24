using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The logic of the calendar parts (time blocks and their states, one to seven days, the all-day row and its tick, month chips in colour, twelve months, the agenda): what they decide, not how they look.</summary>
public class CalendarPartsTests
{
    private static readonly (string, string)[] Words =
    [
        ("l", "L"), ("time.allday", "all day"), ("time.tick", "Tick {title}"), ("time.untick", "Untick {title}"), ("time.done", "done"), ("time.skipped", "skipped"), ("time.busy", "busy"),
        ("year.busy", "has entries"), ("month.more", "+{n}"), ("time.more", "{n} more"), ("clash", "On {other}"), ("month.entries.one", "{n} entry"), ("month.entries.other", "{n} entries"),
        .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i)), .. Enumerable.Range(1, 7).Select(i => ("year.wd." + i, "w" + i)),
        .. Enumerable.Range(1, 12).Select(i => ("day.mon." + i, "Month" + i)),
    ];

    private static string Render(IComponent c, string? token = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), token);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    [Fact]
    public void A_block_writes_its_state_as_a_class_and_in_words_and_an_old_call_still_means_a_normal_block()
    {
        var html = Render(new DayRail("l", [
            new TimeBlock("Plain", 9 * 60, 30),
            new TimeBlock("Done", 10 * 60, 30, 1, State: BlockState.Done, Mark: "spark", Sub: "Room 2"),
            new TimeBlock("Skipped", 11 * 60, 30, 2, State: BlockState.Skipped),
            new TimeBlock("Busy", 12 * 60, 30, 3, State: BlockState.Busy)]));
        Assert.Equal(1, Count(html, "is-done")); Assert.Equal(1, Count(html, "is-skipped")); Assert.Equal(1, Count(html, "is-busy"));
        Assert.Matches("class=\"tg-block cat-0 tg-c-2 [^\"]*\"><b>Plain</b>", html);               // no state: no class, no icon, no word
        Assert.Contains("<i>10:00<i>–10:30</i></i><small> · Room 2</small>", html);
        Assert.Contains("(done)", html); Assert.Contains("(skipped)", html); Assert.Contains("(busy)", html);
        var done = html[html.IndexOf("is-done", StringComparison.Ordinal)..html.IndexOf("Skipped", StringComparison.Ordinal)];
        Assert.Equal(2, Count(done, "class=\"icon bm\""));                                         // the mark and the check
    }

    [Theory]
    [InlineData(1, "tg-cols-1", 1)]
    [InlineData(3, "tg-cols-3", 3)]
    [InlineData(7, "tg-cols-7", 7)]
    public void The_columns_follow_the_number_of_days_and_each_day_has_a_head(int n, string cls, int heads)
    {
        var days = Enumerable.Range(0, n).Select(i => new DayHead(i % 7 + 1, 20 + i, i == 1)).ToArray();
        var html = Render(new WeekGrid("l", days, [(0, new TimeBlock("A", 9 * 60, 60))]));
        Assert.Contains("class=\"wk calgrid " + cls + "\"", html);
        Assert.Equal(heads, Count(html, "class=\"gd[ \"]"));
        Assert.Equal(n, Count(html, "class=\"tg-track"));
        Assert.Equal(n > 1 ? 1 : 0, Count(html, "class=\"gd today\" aria-current=\"date\""));        // today is the second day when there is one
        Assert.DoesNotContain("class=\"wd\"", html);                                               // no all-day items: no row
    }

    [Fact]
    public void An_all_day_item_with_a_tick_is_a_form_with_the_token_and_the_fields_and_one_without_is_a_link_or_a_plate()
    {
        var html = Render(new WeekGrid("l", [new DayHead(1, 21), new DayHead(2, 22)], [])
        {
            AllDay = [[new AllDayItem("Holiday", 1, "/day/21"), new AllDayItem("Pay <it>", 0, "/todo/7") { TickAction = "/todo/tick", TickFields = [("id", "7"), ("back", "/cal")] }], [new AllDayItem("Gift", 0) { TickAction = "/todo/tick", Done = true }]],
        }, "tok123");
        Assert.Contains("<a class=\"wd-chip cat-1\" href=\"/day/21\"><span class=\"wd-t\">Holiday</span></a>", html);
        Assert.Equal(2, Count(html, "<form "));
        Assert.Contains("action=\"/todo/tick\"", html);
        Assert.Contains("value=\"tok123\"", html);                                                 // the session token
        Assert.Contains("name=\"id\" value=\"7\"", html); Assert.Contains("name=\"back\" value=\"/cal\"", html);
        Assert.Contains("name=\"done\" value=\"true\"", html);                                     // open task: asks for done
        Assert.Contains("name=\"done\" value=\"false\"", html);                                    // done task: asks to open it again
        Assert.Contains("aria-label=\"Tick Pay &lt;it&gt;\"", html);                               // the title encoded
        Assert.Contains("<a class=\"wd-t\" href=\"/todo/7\">Pay &lt;it&gt;</a>", html);
        Assert.Contains("all day", html);
    }

    [Fact]
    public void A_month_chip_with_a_category_writes_its_colour_and_a_muted_one_is_past_not_struck()
    {
        var month = Period.Of(PeriodKind.Month, new DateOnly(2026, 12, 1));
        var days = new Dictionary<DateOnly, MonthDay> { [new(2026, 12, 3)] = new(3, [new("A", Cat: 3), new("B", Muted: true, Cat: 14), new("C", Muted: true)], "/d") };
        var html = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), days) { MaxChips = 3 });
        Assert.Contains("<span class=\"mg-chip cat-3\">A</span>", html);
        Assert.Contains("<span class=\"mg-chip cat-4 past\">B</span>", html);                      // 14 is taken modulo ten
        Assert.Contains("<span class=\"mg-chip muted\">C</span>", html);
        Assert.Contains("<span class=\"mg-count\">3</span>", html);                                // chips shown: the count is not the lone mark
        var bare = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), new Dictionary<DateOnly, MonthDay> { [new(2026, 12, 3)] = new(2, [], "/d") }));
        Assert.Contains("mg-count solo", bare);
        Assert.Contains("class=\"mgrid cats\"", html);                                            // chips in colour stay on a phone
        var plain = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), new Dictionary<DateOnly, MonthDay> { [new(2026, 12, 3)] = new(1, [new("A")], "/d") }));
        Assert.Contains("class=\"mgrid\"", plain);                                                // without a colour the grid of the other apps stays as it was
    }

    [Fact]
    public void An_entry_opens_as_a_dialog_only_when_the_page_asks()
    {
        var plain = Render(new DayRail("l", [new TimeBlock("A", 600, 60, 1, "/a")]) { AllDay = [new AllDayItem("B", 1, "/b")] });
        Assert.DoesNotContain("data-dialog", plain);
        var rail = Render(new DayRail("l", [new TimeBlock("A", 600, 60, 1, "/a") { Dialog = true }, new TimeBlock("C", 700, 60) { Dialog = true }]) { AllDay = [new AllDayItem("B", 1, "/b") { Dialog = true }] });
        Assert.Equal(2, rail.Split("data-dialog").Length - 1);                       // never on an entry without an address
        var day = new DateOnly(2026, 12, 2);
        Assert.Contains("data-dialog", Render(new Agenda("l", day, [new AgendaDay(day, [new AgendaEntry("A", "10:00", 1, "/a") { Dialog = true }])])));
    }

    [Fact]
    public void The_days_of_the_neighbouring_months_show_their_entries_only_when_the_page_asks()
    {
        var month = Period.Of(PeriodKind.Month, new DateOnly(2026, 12, 5));
        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2027, 1, 3)), MonthGrid.Weeks(month));
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), MonthGrid.Weeks(Period.Of(PeriodKind.Month, new DateOnly(2026, 2, 5)), DayOfWeek.Sunday));
        var days = new Dictionary<DateOnly, MonthDay> { [new(2026, 11, 30)] = new(1, [new("November", false, 1)], "/before") };
        var empty = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), days));
        Assert.DoesNotContain("November", empty);
        Assert.DoesNotContain("/before", empty);
        var drawn = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), days) { Neighbours = true, Add = static d => "/add/" + d.Day });
        Assert.Contains("class=\"mg-cell out has\"", drawn);
        Assert.Contains("href=\"/before\"", drawn);
        Assert.Contains("href=\"/add/3\"", drawn);
    }

    [Fact]
    public void A_year_has_twelve_months_marks_today_and_links_every_day()
    {
        var html = Render(new YearMonths("l", 2026, new DateOnly(2026, 12, 23), new HashSet<DateOnly> { new(2026, 12, 23), new(2026, 12, 24), new(2026, 2, 3) }, d => "/day/" + d.ToString("yyyy-MM-dd"))
        {
            FirstDay = DayOfWeek.Monday,
        });
        Assert.Equal(12, Count(html, "<section class=\"card ym\">"));
        Assert.Equal(365, Count(html, "<a class=\"ym-d"));
        Assert.Equal(1, Count(html, "ym-d today"));
        Assert.Contains("<a class=\"ym-d today busy\" aria-current=\"date\" href=\"/day/2026-12-23\">23<span class=\"sr-only\"> (has entries)</span></a>", html);
        Assert.Equal(3, Count(html, "ym-d [a-z ]*busy"));          // today may be busy too
        Assert.Contains("href=\"/day/2026-02-03\"", html);
        Assert.Contains("<h2 class=\"ym-t\">Month1</h2>", html);
        Assert.Equal(12, Count(html, "<span class=\"ym-w\" aria-hidden=\"true\">w1</span>"));         // Monday first
        Assert.Contains("<span class=\"ym-d out\"></span>", html);                                // the days before the first of a month are empty cells
    }

    [Fact]
    public void An_agenda_groups_the_days_by_month_marks_today_and_writes_the_entries()
    {
        var html = Render(new Agenda("l", new DateOnly(2026, 12, 24), [
            new AgendaDay(new DateOnly(2026, 12, 23), [new AgendaEntry("A", "all day", 1)], "/d/23"),
            new AgendaDay(new DateOnly(2026, 12, 24), [new AgendaEntry("B", "09:00–10:00", 2, "/e/b", "spark", BlockState.Done), new AgendaEntry("C", "11:00", 3, State: BlockState.Busy)]),
            new AgendaDay(new DateOnly(2027, 1, 1), [new AgendaEntry("D", "all day", 4)])]));
        Assert.Equal(["Month12 2026", "Month1 2027"], Regex.Matches(html, "<h2 class=\"sm-title\">([^<]*)</h2>").Select(m => m.Groups[1].Value).ToArray());
        Assert.Equal(3, Count(html, "class=\"srow\""));
        Assert.Equal(1, Count(html, "class=\"sd today\" aria-current=\"date\""));
        Assert.Contains("<a class=\"sd\" href=\"/d/23\">", html);
        Assert.Contains("<a class=\"se cat-2 is-done\" href=\"/e/b\">", html);
        Assert.Contains("<div class=\"se cat-3 is-busy\">", html);
        Assert.Contains("<span>09:00–10:00</span>", html);
        Assert.Equal(1, Count(html, "class=\"icon bm\"") / 2);                                    // the mark and the check of B
    }

    [Fact]
    public void Circles_have_their_own_size_and_a_coloured_month_has_level_tiles()
    {
        var year = Repo.Read("src", "Base.Ui", "Components", "YearMonths", "YearMonths.css");
        Assert.Contains("width: var(--yd); height: var(--yd); border-radius: 50%;", year);       // the circle follows its own size, not the column
        Assert.Contains("height: calc(var(--yd) + 8px); padding-bottom: 8px;", year);           // the band of the dot, below the circle
        var month = Repo.Read("src", "Base.Ui", "Components", "MonthGrid", "MonthGrid.css");
        Assert.Contains(".mgrid.cats .mg-day { height: 100%; }", month);
        Assert.Contains(".mgrid.cats .mg-num { height: 26px; line-height: 26px; }", month);
        Assert.DoesNotContain("\n.mg-day { height: 100%", month);                                   // a grid without colours stays as it was
    }

    [Fact]
    public void A_coloured_month_writes_the_extra_chips_of_a_tall_day_with_the_true_rest_of_each_count()
    {
        var day = new DateOnly(2026, 12, 3);
        var chips = Enumerable.Range(1, 5).Select(i => new MonthChip("c" + i, Cat: i)).ToArray();
        var html = Render(new MonthGrid("l", Period.Of(PeriodKind.Month, day), day, new Dictionary<DateOnly, MonthDay> { [day] = new(8, chips, "/d") }) { MaxChips = 3 });
        Assert.Equal(2, Count(html, "mg-chip mg-x "));
        Assert.Contains("<span class=\"mg-more mg-m3\">+5</span><span class=\"mg-more mg-m4\">+4</span><span class=\"mg-more mg-m5\">+3</span><span class=\"mg-more mg-m6\">+3</span>", html);
        var plain = Render(new MonthGrid("l", Period.Of(PeriodKind.Month, day), day, new Dictionary<DateOnly, MonthDay> { [day] = new(3, [new("A"), new("B"), new("C")], "/d") }));
        Assert.DoesNotContain("mg-x", plain);                                                        // a grid without colours writes what it always wrote
        Assert.Contains("<span class=\"mg-more\">+1</span>", plain);
    }

    [Fact]
    public void Lanes_give_longer_and_earlier_bars_the_upper_lanes_and_single_entries_the_free_ones()
    {
        static string Show(string?[][] days) => string.Join(" | ", SpanLanes.Place(days).Select(d => string.Join(",", d.Select(c => c.Item < 0 ? "-" : c.Item + "x" + c.Days))));
        Assert.Equal("", Show([[]]));
        Assert.Equal("0x1,1x1", Show([[null, null]]));                                            // singles keep the page's order
        Assert.Equal("1x2,0x1 | 0x0", Show([[null, "a"], ["a"]]));                                // the bar goes above the single entry of its first day
        Assert.Equal("0x2,1x2 | 1x0,0x0", Show([["a", "b"], ["b", "a"]]));                        // as long and as early: the page's order of the first day
        Assert.Equal("0x3 | 1x0,0x1 | 0x0", Show([["a"], [null, "a"], ["a"]]));
        Assert.Equal("0x2 | 0x0,1x2 | -,0x0 | 0x1", Show([["a"], ["a", "b"], ["b"], [null]]));    // lane 0 of the third day stays free: the second bar keeps its lane
        Assert.Equal("0x1,1x1", Show([["a", "a"]]));                                              // a key twice on a day: the second is single
        Assert.Equal("0x1 |  | 0x1", Show([["a"], [], ["a"]]));                                   // a day without the key ends the bar
    }

    [Fact]
    public void A_month_draws_a_bar_once_per_week_in_one_lane_and_a_timed_entry_as_a_dot_a_time_and_a_title()
    {
        var month = Period.Of(PeriodKind.Month, new DateOnly(2026, 12, 5));
        var trip = new MonthChip("Trip", Cat: 2) { Span = "t" };
        var days = new Dictionary<DateOnly, MonthDay>
        {
            [new(2026, 12, 5)] = new(1, [trip], "/5"),
            [new(2026, 12, 6)] = new(1, [trip], "/6"),
            [new(2026, 12, 7)] = new(2, [new MonthChip("Dentist", Cat: 3) { Time = "08:30" }, trip], "/7"),
        };
        var html = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), days) { MaxChips = 3 });
        Assert.Contains("class=\"mgrid cats spans\"", html);
        Assert.Contains("<span class=\"mg-chip cat-2 mg-bar mg-w2 mg-cr\">Trip</span>", html);          // Saturday and Sunday, goes on
        Assert.Contains("<span class=\"mg-chip cat-2 mg-bar mg-cl\">Trip</span>", html);                // Monday starts the next week's bar
        Assert.Contains("<span class=\"mg-chip mg-gap mg-tail\"><span class=\"sr-only\">Trip</span></span>", html);
        Assert.Contains("<span class=\"mg-chip cat-3 mg-timed\"><i class=\"mg-dot\" aria-hidden=\"true\"></i><span class=\"mg-time\">08:30</span> <span class=\"mg-text\">Dentist</span></span>", html);
        var more = Render(new MonthGrid("l", month, new DateOnly(2026, 12, 2), new Dictionary<DateOnly, MonthDay> { [new(2026, 12, 7)] = new(5, [trip, new("a", Cat: 1), new("b", Cat: 1)], "/7") }) { MaxChips = 2 });
        Assert.Contains("+3", more);
    }

    [Fact]
    public void All_day_entries_over_several_days_are_one_bar_and_what_has_no_room_is_counted_and_leads_to_the_day()
    {
        var days = new[] { new DayHead(1, 21), new DayHead(2, 22), new DayHead(3, 23) };
        var trip = new AllDayItem("Trip", 2, "/trip") { Span = "t" };
        IReadOnlyList<IReadOnlyList<AllDayItem>> all = [[trip], [new("B", 1), new("C", 3), new("D", 4), trip], []];
        var html = Render(new WeekGrid("l", days, []) { AllDay = all, AllDayMoreHref = d => "/day/" + d });
        Assert.Contains("<a class=\"wd-chip cat-2 wd-bar wd-w2\" href=\"/trip\"><span class=\"wd-t\">Trip</span></a>", html);
        Assert.Contains("<div class=\"wd-chip wd-gap\"><span class=\"sr-only\">Trip</span></div>", html);
        Assert.Contains("<div class=\"wd-chip cat-3 wd-p\">", html);                             // the third line: not on a phone
        Assert.Contains("<div class=\"wd-chip cat-4 wd-x\">", html);                             // the fourth: nowhere
        Assert.Contains("class=\"wd-more wd-more-w\" href=\"/day/1\" aria-label=\"1 more\">+1</a>", html);
        Assert.Contains("class=\"wd-more wd-more-p\" href=\"/day/1\" aria-label=\"2 more\">+2</a>", html);
        var every = Render(new WeekGrid("l", days, []) { AllDay = all });
        Assert.DoesNotContain("wd-more", every);
        Assert.DoesNotContain("wd-x", every);
    }

    [Fact]
    public void A_calendars_stripe_is_two_classes_on_every_shape_and_nothing_without_it()
    {
        var day = new DateOnly(2026, 12, 2);
        var rail = Render(new DayRail("l", [new TimeBlock("A", 600, 60, 1) { Edge = 3 }]) { AllDay = [new AllDayItem("B", 1) { Edge = 13 }] });
        Assert.Contains("tg-block cat-1 ", rail); Assert.Equal(2, Count(rail, "edged edge-3"));
        var month = Render(new MonthGrid("l", Period.Of(PeriodKind.Month, day), day, new Dictionary<DateOnly, MonthDay> { [day] = new(1, [new("C", Cat: 1) { Edge = 3 }]) }));
        Assert.Contains("mg-chip cat-1 edged edge-3", month);
        Assert.Contains("se cat-1 edged edge-3", Render(new Agenda("l", day, [new AgendaDay(day, [new AgendaEntry("D", "9:00", 1) { Edge = 3 }])])));
        Assert.DoesNotContain("edged", Render(new DayRail("l", [new TimeBlock("A", 600, 60, 1)]) { AllDay = [new AllDayItem("B", 1)] }));
    }

    [Fact]
    public void A_clash_is_a_sign_with_its_words_in_the_tooltip_and_for_a_screen_reader()
    {
        var html = Render(new DayRail("l", [new TimeBlock("A", 600, 60) { Alert = new("clash", ("other", "Dentist")) }, new TimeBlock("B", 700, 60)]));
        Assert.Equal(1, Count(html, "class=\"tg-alert\" title=\"On Dentist\""));
        Assert.Contains("<span class=\"sr-only\">On Dentist</span></em>", html);
        Assert.Equal(1, Count(html, "alerted"));
    }

    [Fact]
    public void An_agenda_has_a_narrow_form_a_place_of_its_own_and_a_piece_that_goes_on()
    {
        var day = new DateOnly(2026, 12, 2);
        AgendaDay[] days = [new(day, [new AgendaEntry("A", "10:00", 1, "/a") { Place = "Hall", Selected = true }]), new(new(2027, 1, 1), [new AgendaEntry("B", "all day", 2)])];
        var wide = Render(new Agenda("l", day, days));
        Assert.Contains("aria-current=\"true\"", wide);
        Assert.Contains("<span>10:00</span><span class=\"se-place\">Hall</span>", wide);
        var narrow = Render(new Agenda("l", day, days) { Narrow = true });
        Assert.Contains("class=\"card sched narrow\"", narrow);
        Assert.Contains("<span>10:00 · Hall</span>", narrow);
        var more = Render(new Agenda("l", day, days) { After = new DateOnly(2026, 12, 31) });
        Assert.DoesNotContain("<section", more);
        Assert.DoesNotContain("Month12", more);                                                   // the month already shown has no heading again
        Assert.Contains("<h2 class=\"sm-title\">Month1 2027</h2>", more);
        Assert.StartsWith("<div class=\"srow\">", more);
    }

    [Fact]
    public void A_block_that_began_before_the_grid_ends_where_it_ends_and_an_entry_of_the_night_is_a_pale_plate()
    {
        var html = Render(new DayRail("l", [new TimeBlock("A", 4 * 60, 4 * 60)]) { FromHour = 7, ToHour = 20, AllDay = [new AllDayItem("Night until 06:00", 2, "/n") { Early = true }] });
        Assert.Matches("tg-block cat-0 tg-c-2 tg-r-1 tg-s-4[ \"]", html);          // 04:00 to 08:00 on a grid from 07:00: one hour is left
        Assert.Contains("wd-chip wd-early cat-2", html);
    }

    [Fact]
    public void The_calendars_bar_stands_at_the_same_height_in_the_split_view()
    {
        var split = Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitView.css");
        var top = Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css");
        Assert.Contains(".shell:not(.topbar, .in-desk) > .shell-body > .shell-main { padding-top: var(--s2); }", top);
        var room = split.IndexOf(".shell-main:has(> .page > .calbar) { padding-top: var(--s2); }", StringComparison.Ordinal);
        Assert.True(room > split.IndexOf("> .shell-main { display: flex; flex-direction: column; min-height: 0; padding-top: var(--s5)", StringComparison.Ordinal), "the calendar's rule has to follow the split view's own");
    }
}
