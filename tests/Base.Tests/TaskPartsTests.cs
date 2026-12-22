using Base.Ui;

namespace Base.Tests;

/// <summary>The shared parts of the desktop taskbar (decision 817): the round close button, the anchored popover, the window-list row, the taskbar key with its strokes, and the drag helper and the placing of a popover (run in node).</summary>
public class TaskPartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("common.close", "Close"), ("desk.close_named", "Close {name}"), ("desk.minimised", "Minimised"), ("desk.window_list", "Windows"), ("desk.dock", "Dock"), ("desk.start", "Start"), ("desk.app_menu", "App menu"), ("desk.open", "Open"), ("desk.unpin", "Unpin"), ("desk.layouts", "Layouts"), ("desk.maximize", "Maximise"), ("desk.minimize", "Minimise"), ("desk.fullscreen", "Full screen")]));

    private static int Count(string html, string part) => System.Text.RegularExpressions.Regex.Matches(html, System.Text.RegularExpressions.Regex.Escape(part)).Count;

    [Fact]
    public void The_round_close_button_is_an_icon_only_button_with_a_name_and_no_action_of_its_own()
    {
        var plain = Render(new RoundClose());
        Assert.Contains("<button class=\"rx\" type=\"button\" data-act=\"close\" aria-label=\"Close\">", plain);
        var named = Render(new RoundClose { Name = "Session 2" });
        Assert.Contains("aria-label=\"Close Session 2\"", named);
        Assert.DoesNotContain(">Close<", named);                    // icon only: no visible text
        Assert.DoesNotContain("<b>", Render(new RoundClose { Name = "<b>" }));      // a title is data: encoded
    }

    [Fact]
    public void A_window_row_has_the_title_that_activates_and_the_round_x_that_closes_and_nothing_else()
    {
        var current = Render(new WindowRow("Session 1") { Current = true });
        Assert.Contains("class=\"wrow cur\"", current);
        Assert.Contains("aria-current=\"true\"", current);
        Assert.Equal(1, Count(current, "data-act=\"activate\""));
        Assert.Equal(1, Count(current, "data-act=\"close\""));
        Assert.Contains("aria-label=\"Close Session 1\"", current);
        var other = Render(new WindowRow("Session 2") { Minimised = true });
        Assert.DoesNotContain("aria-current", other);
        Assert.Contains("class=\"wrow min\"", other);
        Assert.DoesNotContain("aria-haspopup", other);             // no "⋮" menu on a row
        Assert.Equal(2, Count(other, "<button"));                   // the title and the X, nothing else
    }

    [Fact]
    public void A_taskbar_key_has_one_accent_stroke_for_the_active_app_two_for_several_windows_and_a_grey_one_in_the_background()
    {
        var app = new AppEntry("todo", "Todo", "/icon.svg", "/base/catalog");
        Assert.Equal(1, Count(Render(new TaskKey(app) { Strokes = 1 }), "<i class=\"on\"></i>"));
        Assert.Equal(2, Count(Render(new TaskKey(app) { Strokes = 3 }), "<i class=\"on\"></i>"));
        Assert.Equal(2, Count(Render(new TaskKey(app) { Strokes = 9 }), "<i class=\"on\"></i>"));
        var back = Render(new TaskKey(app) { Background = true });
        Assert.Contains("<i></i>", back);
        Assert.DoesNotContain("class=\"on\"", back);
        var none = Render(new TaskKey(app));                         // the 3D picture is an <img> (decision 843), so count the stroke tags only
        Assert.Equal(0, Count(none, "<i>") + Count(none, "<i class"));
    }

    [Fact]
    public void A_taskbar_key_shows_a_number_only_for_notices_never_for_windows()
    {
        var app = new AppEntry("todo", "Todo", "/icon.svg", "/base/catalog");
        Assert.DoesNotContain("d-kn", Render(new TaskKey(app) { Strokes = 4 }));
        Assert.DoesNotContain("data-count", Render(new TaskKey(app) { Strokes = 4 }));
        Assert.Contains("<span class=\"d-kn\">2</span>", Render(new TaskKey(app) { Notices = 2 }));
    }

    [Fact]
    public void An_anchored_popover_is_a_browser_popover_with_its_place_and_its_script()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new AnchoredPopover("clock", new Text("x")) { Align = PopoverAlign.Center, Below = true, LabelKey = "desk.window_list" }.Write(ref h), HtmlWriterTests.Texts([("desk.window_list", "Windows")]));
        Assert.Contains("popover", html);
        Assert.Contains("id=\"clock\"", html);
        Assert.Contains("data-align=\"center\"", html);
        Assert.Contains("data-below", html);
        Assert.Contains("aria-label=\"Windows\"", html);
    }

    [Fact]
    public async Task The_drag_helper_and_the_popover_place_are_right() => await NodeRun.Test("task-parts.test.mjs", TestContext.Current.CancellationToken, "Drag.js", "Anchored.js");

    [Fact]
    public async Task The_rules_of_the_free_grid_push_the_items_a_drop_covers_and_settle_the_default_arrangement() => await NodeRun.Test("desk-grid.test.mjs", TestContext.Current.CancellationToken, "DeskGrid.js");

    [Fact]
    public void The_drag_helper_is_the_only_place_that_listens_to_the_pointer_for_a_drag_and_the_desk_uses_it()
    {
        Assert.Contains("import { dragGesture } from './Drag.js'", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "Desk.js"));
        Assert.Contains("import { dragGesture } from './Drag.js'", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "GridMove.js"));         // the wall's icons and the widgets move through the grid helper (decision 870), which uses the one drag helper
        Assert.Contains("moveOnGrid", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "DeskIcons.js"));
        Assert.DoesNotContain("dragstart", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "DeskIcons.js"));         // the icons use the helper, not the browser's own drag and drop (which has no finger)
        Assert.DoesNotContain("innerHTML", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "Drag.js"));
    }

    // ---- the one continuous taskbar (step b) ----

    [Fact]
    public void The_taskbar_is_one_bar_start_and_search_at_the_left_the_keys_in_the_middle_and_the_tray_at_the_right()
    {
        AppEntry[] apps = [new("todo", "Todo", "/icon.svg", "/base/catalog"), new("notes", "Notes", "/icon.svg", "/base/catalog")];
        var html = Render(new DeskDock(apps, "/base/catalog") { Lead = new Inline(static (ref Html h) => { h.Open(Tag.Button); h.Class("d-sk"u8); h.Close(Tag.Button); }), Tray = new Inline(static (ref Html h) => { h.Open(Tag.Span); h.Class("d-tray"u8); h.Close(Tag.Span); }) });
        var start = html.IndexOf("d-start-btn", StringComparison.Ordinal);
        var search = html.IndexOf("d-sk", StringComparison.Ordinal);
        var keys = html.IndexOf("class=\"d-keys\"", StringComparison.Ordinal);
        var tray = html.IndexOf("class=\"d-tray\"", StringComparison.Ordinal);
        Assert.True(start >= 0 && start < search && search < keys && keys < tray, "start, search, keys, tray in this order");
        Assert.Equal(1, Count(html, "<nav"));                                   // one bar
        Assert.Equal(2, Count(html, "class=\"d-strokes\""));                    // every pinned key has its strokes
        Assert.DoesNotContain("data-count", html);
    }

    [Fact]
    public void The_calendar_under_the_notices_is_a_table_of_the_month_with_today_marked_once()
    {
        var html = HtmlWriterTests.Render((ref Html h) => DeskCalendar.Write(ref h), HtmlWriterTests.Texts([("desk.calendar", "Calendar"), ("desk.month_prev", "Prev"), ("desk.month_next", "Next"), ("fmt.today", "Today"), .. Enumerable.Range(1, 12).Select(i => ("fmt.month." + i, "M" + i)), .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i))]));
        Assert.Equal(7, Count(html, "<th "));
        Assert.Equal(1, Count(html, "class=\"today\""));
        Assert.Equal(1, Count(html, "aria-current=\"date\""));
        Assert.Contains("aria-label=\"Calendar\"", html);
    }
}
