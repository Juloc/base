using Base.Ui;

namespace Base.Tests;

/// <summary>The logic of the parts of kit slice 2 (1.4): what a part decides, not how it looks (the catalogue and the demo page show that).</summary>
public class KitParts2Tests
{
    private static string Render(IComponent c, params (string, string)[] texts) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(texts));

    [Fact]
    public void A_hint_action_that_posts_travels_in_the_cookie_and_is_read_back_checked()
    {
        var raw = HintCookie.Encode("k", [], new HintAction("/l/undo?id=5", "k.undo", Post: true));
        Assert.EndsWith("|post", raw);
        Assert.True(HintCookie.Decode(raw)!.Action!.Value.Post);
        Assert.False(HintCookie.Decode(HintCookie.Encode("k", [], new HintAction("/l/undo", "k.undo")))!.Action!.Value.Post);
        Assert.Null(HintCookie.Decode("k||/l/undo|k.undo|other")!.Action);          // only the word post is a fifth part
        Assert.Null(HintCookie.Decode("k||https://example.com/x|k.undo|post")!.Action);           // never another server
    }

    [Fact]
    public void A_choice_of_three_posts_an_empty_value_one_or_zero_and_reads_anything_else_as_none()
    {
        Assert.Equal(["", "1", "0"], [TriState.ValueOf(null), TriState.ValueOf(true), TriState.ValueOf(false)]);
        Assert.Equal([null, true, false, null, null], [TriState.Parse(null), TriState.Parse("1"), TriState.Parse("0"), TriState.Parse("2"), TriState.Parse("true")]);
    }

    [Fact]
    public void The_steps_of_a_run_are_done_before_the_current_one_running_or_failed_on_it_and_waiting_after()
    {
        string[] keys = ["a", "b", "c"];
        Assert.Equal([ApplyState.Running, ApplyState.Waiting, ApplyState.Waiting], ApplySteps.Progress(keys, 0).Select(s => s.State));
        Assert.Equal([ApplyState.Done, ApplyState.Running, ApplyState.Waiting], ApplySteps.Progress(keys, 1).Select(s => s.State));
        Assert.Equal([ApplyState.Done, ApplyState.Done, ApplyState.Done], ApplySteps.Progress(keys, 3).Select(s => s.State));
        Assert.Equal([ApplyState.Done, ApplyState.Failed, ApplyState.Waiting], ApplySteps.Progress(keys, 1, failed: true).Select(s => s.State));
        var rolled = ApplySteps.Progress(keys, 2, failed: true, rollbackKey: "r");
        Assert.Equal([ApplyState.Done, ApplyState.Done, ApplyState.Failed, ApplyState.Running], rolled.Select(s => s.State));
        Assert.Equal("r", rolled[3].TextKey);
        Assert.Equal(3, ApplySteps.Progress(keys, 3, failed: true, rollbackKey: "r").Length);      // nothing failed past the end: no rollback
    }

    [Theory]
    [InlineData(8 * 60, 8, 18, 1)]            // the start of the grid is the first row
    [InlineData(8 * 60 + 14, 8, 18, 1)]
    [InlineData(8 * 60 + 15, 8, 18, 2)]
    [InlineData(9 * 60 + 30, 8, 18, 7)]
    [InlineData(7 * 60, 8, 18, 1)]            // before the grid: the first row
    [InlineData(23 * 60, 8, 18, 40)]          // after it: the last row
    public void A_block_stands_in_the_row_of_the_quarter_of_an_hour_it_starts_in(int minute, int from, int to, int row)
    {
        Assert.Equal(row, TimeGrid.Row(minute, from, to));
    }

    [Theory]
    [InlineData(15, 1, 1)]
    [InlineData(16, 1, 2)]                    // a started quarter counts
    [InlineData(90, 5, 6)]
    [InlineData(0, 1, 1)]                     // at least one row
    [InlineData(600, 36, 5)]                  // never past the last row (40 rows from 8 to 18)
    public void A_block_is_as_high_as_it_lasts_in_whole_quarters_and_stays_inside_the_grid(int minutes, int row, int span)
    {
        Assert.Equal(span, TimeGrid.Span(minutes, row, 8, 18));
    }

    [Fact]
    public void The_times_of_a_block_are_written_as_a_range_and_the_end_past_midnight_wraps()
    {
        Assert.Equal("09:30–10:15", TimeGrid.Range(9 * 60 + 30, 45));
        Assert.Equal("23:30–00:30", TimeGrid.Range(23 * 60 + 30, 60));
    }

    [Fact]
    public void Blocks_that_overlap_take_lanes_side_by_side_and_blocks_that_do_not_stay_alone()
    {
        TimeBlock[] blocks = [new("a", 9 * 60, 60), new("b", 9 * 60 + 30, 60), new("c", 12 * 60, 30), new("d", 9 * 60 + 45, 15), new("e", 10 * 60 + 30, 30)];
        var lanes = TimeGrid.Lanes(blocks);
        Assert.Equal((0, 3), lanes[0]);          // a: 9:00-10:00 first lane of a group of three (a, b, d)
        Assert.Equal((1, 3), lanes[1]);          // b: 9:30-10:30 second
        Assert.Equal((0, 1), lanes[2]);          // c is alone
        Assert.Equal((2, 3), lanes[3]);          // d: 9:45 overlaps a and b: third lane
        Assert.Equal((0, 1), lanes[4]);          // e: starts when the group of a, b, d has ended (10:30): its own group
    }

    [Fact]
    public void Blocks_one_after_the_other_have_one_lane_each()
    {
        var lanes = TimeGrid.Lanes([new("a", 9 * 60, 30), new("b", 9 * 60 + 30, 30)]);
        Assert.All(lanes, l => Assert.Equal((0, 1), l));
        Assert.Empty(TimeGrid.Lanes([]));
    }

    [Fact]
    public void A_grid_window_is_made_sane()
    {
        Assert.Equal((8, 18), TimeGrid.Window(8, 18));
        Assert.Equal((23, 24), TimeGrid.Window(30, 5));
        Assert.Equal((5, 6), TimeGrid.Window(5, 5));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(9, 3)]
    [InlineData(-2, 0)]
    public void A_day_shows_one_dot_for_each_thing_due_and_never_more_than_three(int due, int dots)
    {
        Assert.Equal(dots, WeekStrip.Dots(due));
    }

    [Fact]
    public void A_year_has_the_weeks_of_its_iso_year_and_a_week_is_shaded_by_its_share_of_the_top()
    {
        Assert.Equal(53, YearGrid.Weeks(2026));
        Assert.Equal(52, YearGrid.Weeks(2025));
        Assert.Equal([0, 1, 1, 2, 3, 4, 4], [YearGrid.Level(0, 8), YearGrid.Level(1, 8), YearGrid.Level(2, 8), YearGrid.Level(3, 8), YearGrid.Level(5, 8), YearGrid.Level(8, 8), YearGrid.Level(20, 8)]);
        Assert.Equal(0, YearGrid.Level(5, 0));
    }

    [Theory]
    [InlineData("report.final.pdf", "PDF")]
    [InlineData("backup.tar.gz", "GZ")]
    [InlineData("Makefile", "")]
    [InlineData(".env", "")]
    [InlineData("name.", "")]
    [InlineData("a.markdown", "")]            // a long ending is no ending
    public void The_ending_of_a_file_name_is_written_in_capitals_on_its_tile(string name, string ending)
    {
        Assert.Equal(ending, FileTile.EndingOf(name));
    }

    [Fact]
    public void A_tile_with_a_thumbnail_shows_the_image_and_one_without_shows_its_ending_and_the_name_is_encoded()
    {
        var thumb = Render(new FileTile("a<b>.png", "1 KB") { Thumb = "/files/1/thumb" });
        Assert.Contains("<img src=\"/files/1/thumb\"", thumb);
        Assert.Contains("a&lt;b&gt;.png", thumb);
        Assert.DoesNotContain("a<b>", thumb);
        var plain = Render(new FileTile("x.pdf") { Ending = "PDF", Cat = 8 });
        Assert.Contains("<b>PDF</b>", plain);
        Assert.Contains("cat-8", plain);
    }

    [Theory]
    [InlineData("DE", "\U0001F1E9\U0001F1EA")]
    [InlineData("us", "\U0001F1FA\U0001F1F8")]
    [InlineData("D", "")]
    [InlineData("D1", "")]
    [InlineData("DEU", "")]
    public void The_flag_of_a_country_is_made_of_the_two_letters_of_its_code(string code, string flag)
    {
        Assert.Equal(flag, CountryList.Flag(code));
    }

    [Theory]
    [InlineData("error", "error")]
    [InlineData("warn", "warn")]
    [InlineData("TRACE", "info")]
    [InlineData("", "info")]
    public void A_log_line_of_an_unknown_level_is_an_info_line(string level, string expected)
    {
        Assert.Equal(expected, LogView.LevelOf(level));
    }

    [Fact]
    public void A_log_writes_each_line_with_its_level_in_words_and_encodes_the_text()
    {
        var html = Render(new LogView("l", [new LogLine("error", "<script>x</script>", "14:02")]), ("log.level.error", "error"), ("l", "Log"));
        Assert.Contains("ll-error", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public void A_toast_action_is_a_link_or_a_form_that_posts()
    {
        (string, string)[] texts = [("t.text", "Moved."), ("t.undo", "Undo")];
        var link = Render(new Toast(new T("t.text"), new HintAction("/undo", "t.undo")), texts);
        Assert.Contains("<a class=\"btn sm toast-action\" href=\"/undo\">", link);
        var post = Render(new Toast(new T("t.text"), new HintAction("/undo", "t.undo", Post: true)), texts);
        Assert.Contains("<form class=\"toast-form\" method=\"post\" action=\"/undo\">", post);
        Assert.Contains("<button class=\"btn sm toast-action\" type=\"submit\">Undo</button>", post);
        Assert.DoesNotContain("<form", Render(new Toast(new T("t.text")), texts));
    }

    private static readonly (string, string)[] WeekTexts = [("w.l", "Week"), ("fmt.weekday.1", "Mon"), ("fmt.weekday.2", "Tue"), ("fmt.weekday.3", "Wed"), ("fmt.weekday.4", "Thu"), ("fmt.weekday.5", "Fri"), ("fmt.weekday.6", "Sat"), ("fmt.weekday.7", "Sun"), ("a.open", "Open {title}")];

    private static DayHead[] Heads(int n) => [.. Enumerable.Range(0, n).Select(i => new DayHead(i % 7 + 1, i + 1))];

    [Fact]
    public void WeekGrid_ThreeDays_WritesColumnClass()
    {
        var html = Render(new WeekGrid("w.l", Heads(3), [(0, new TimeBlock("A", 9 * 60, 60))]), WeekTexts);
        Assert.Contains("<div class=\"wk wk-n3\"", html);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "class=\"wk-day").Count);
    }

    [Fact]
    public void WeekGrid_SevenDays_NoColumnClass()
    {
        var html = Render(new WeekGrid("w.l", Heads(7), []), WeekTexts);
        Assert.Contains("<div class=\"wk\"", html);
        Assert.DoesNotContain("wk-n", html);
    }

    [Fact]
    public void WeekGrid_AllDay_PrefixesWeekday()
    {
        var html = Render(new WeekGrid("w.l", Heads(3), []) { AllDay = [(1, new AllDayChip("Holiday", 2)), (2, new AllDayChip("Birthday", 4, "/x"))] }, WeekTexts);
        Assert.Contains("Tue · Holiday", html);
        Assert.Contains("Wed · Birthday", html);
        Assert.True(html.IndexOf("tg-allday", StringComparison.Ordinal) < html.IndexOf("wk-head", StringComparison.Ordinal));
        Assert.True(html.IndexOf("Tue · Holiday", StringComparison.Ordinal) < html.IndexOf("Wed · Birthday", StringComparison.Ordinal));
    }

    [Fact]
    public void WeekGrid_EmptyAllDay_WritesNoChips()
    {
        Assert.DoesNotContain("tg-allday", Render(new WeekGrid("w.l", Heads(3), []), WeekTexts));
        Assert.DoesNotContain("tg-allday", Render(new DayRail("w.l", []), WeekTexts));
    }

    [Fact]
    public void DayRail_AllDay_ExternalHasIconAndLabel()
    {
        var html = Render(new DayRail("w.l", []) { AllDay = [new AllDayChip("Pay rent", 0, "/todo/1") { Neutral = true, External = true, LabelKey = "a.open" }] }, WeekTexts);
        Assert.Contains("aria-label=\"Open Pay rent\"", html);
        Assert.Contains("chip neutral", html);
        Assert.Contains("chip-t", html);
        Assert.Contains("external", html);
        Assert.DoesNotContain("tint-dot", html);
        Assert.True(html.IndexOf("tg-allday", StringComparison.Ordinal) < html.IndexOf("class=\"tg tg-day", StringComparison.Ordinal));
    }

    [Fact]
    public void WeekGrid_MoreThanSevenDays_DoesNotThrow()
    {
        var html = Render(new WeekGrid("w.l", Heads(9), [(8, new TimeBlock("Z", 9 * 60, 30))]) { AllDay = [(8, new AllDayChip("Lost"))] }, WeekTexts);
        Assert.DoesNotContain("wk-n", html);
        Assert.Equal(7, System.Text.RegularExpressions.Regex.Matches(html, "class=\"wk-day").Count);
    }
}
