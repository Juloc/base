using Base.Ui;

namespace Base.Tests;

/// <summary>The shared parts of the desktop taskbar (decision 817): the round close button, the anchored popover, the window-list row, the taskbar key with its strokes, and the drag helper and the placing of a popover (run in node).</summary>
public class TaskPartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("common.close", "Close"), ("desk.close_named", "Close {name}"), ("desk.minimised", "Minimised"), ("desk.window_list", "Windows")]));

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
    public void A_taskbar_key_has_one_accent_stroke_per_window_of_the_active_app_at_most_five_and_a_grey_one_in_the_background()
    {
        var app = new AppEntry("todo", "Todo", "/icon.svg", "/base/catalog");
        Assert.Equal(3, Count(Render(new TaskKey(app) { Strokes = 3 }), "<i class=\"on\"></i>"));
        Assert.Equal(5, Count(Render(new TaskKey(app) { Strokes = 9 }), "<i class=\"on\"></i>"));
        var back = Render(new TaskKey(app) { Background = true });
        Assert.Contains("<i></i>", back);
        Assert.DoesNotContain("class=\"on\"", back);
        Assert.Equal(0, Count(Render(new TaskKey(app)), "<i"));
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
    public void The_drag_helper_is_the_only_place_that_listens_to_the_pointer_for_a_drag_and_the_desk_uses_it()
    {
        Assert.Contains("import { dragGesture } from './Drag.js'", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "Desk.js"));
        Assert.DoesNotContain("innerHTML", Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "Drag.js"));
    }
}
