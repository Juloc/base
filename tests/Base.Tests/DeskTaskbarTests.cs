using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>The pure logic of the desk's taskbar and window management (decisions 819 to 821), run in node: the strokes of a key, the window list and what its X closes, stale session entries, the six layouts, the keys that never take a key of the browser.</summary>
public class DeskTaskbarTests
{
    private static string Read(string file) => Repo.Read("src", "Base.Ui", "Components", "DeskFrame", file);

    [Fact]
    public async Task The_model_gives_one_stroke_per_window_of_the_active_app_and_closes_only_the_row_that_was_asked() =>
        await NodeRun.Test("desk-model.test.mjs", TestContext.Current.CancellationToken, "DeskModel.js");

    [Fact]
    public async Task The_six_layouts_fill_the_work_area_and_the_keys_never_take_a_key_of_the_browser() =>
        await NodeRun.Test("desk-layouts-keys.test.mjs", TestContext.Current.CancellationToken, "DeskLayouts.js", "DeskKeys.js");

    [Fact]
    public void The_server_lists_the_six_layouts_and_every_zone_is_a_state_it_keeps()
    {
        var states = Base.Ui.DeskWindow.States;
        foreach (var zone in new[] { "left", "right", "tl", "tr", "bl", "br", "third1", "third2", "third3", "l23", "r23", "max" }) Assert.Contains(zone, states);
        var layouts = Regex.Matches(Read("DeskLayouts.js"), @"\{ id: '(\w+)', zones: \[([^\]]*)\] \}");
        Assert.Equal(6, layouts.Count);
        var frame = Read("DeskFrame.cs");
        foreach (Match layout in layouts) Assert.Contains($"(\"{layout.Groups[1].Value}\", [", frame);                 // the picker the server writes has every layout of the script
        foreach (var zone in new[] { "l23", "r23", "max" }) Assert.Contains($"\"{zone}\"", frame);
    }

    [Fact]
    public void The_stylesheet_gives_the_preview_the_same_rules_as_the_window_so_it_matches_it()
    {
        var css = Read("DeskFrame.css");
        foreach (var zone in new[] { "max", "left", "right", "tl", "tr", "bl", "br", "third1", "third2", "third3", "l23", "r23" })
        {
            var rule = Regex.Match(css, @"\.d-work > \.d-win\.st-" + zone + @", \.d-snap\." + zone + @" \{[^}]*\}");
            Assert.True(rule.Success, "the window and its preview share one rule for " + zone);
        }
        Assert.DoesNotContain("calc(50% - 9px)", css);                         // the old 6 px inset of the preview
    }

    [Fact]
    public void The_desk_binds_no_browser_key_and_leaves_text_fields_alone()
    {
        var desk = Read("Desk.js");
        Assert.Contains("isTextTarget(e.target)", desk);
        Assert.Contains("matchBinding(this.#bindings, e)", desk);
        var switcher = Read("Switch.js");
        Assert.DoesNotContain("'Tab'", switcher);                              // Alt+Tab is never taken
        Assert.DoesNotMatch(@"e\.key === 'Tab'", desk.Replace("if (e.key === 'Tab' && !e.altKey && !e.ctrlKey && !e.metaKey)", ""));
        Assert.Contains("isTextTarget(e.target)", switcher);
    }

    [Fact]
    public void The_window_list_closes_by_the_model_and_never_activates_first()
    {
        var desk = Read("Desk.js");
        var rowAct = desk[desk.IndexOf("#rowAct(act, row)", StringComparison.Ordinal)..];
        rowAct = rowAct[..rowAct.IndexOf("// hovering the key", StringComparison.Ordinal)];
        Assert.Contains("closeTarget(entries, ref)", rowAct);
        var closeBranch = rowAct[..rowAct.IndexOf("this.#closeList();", StringComparison.Ordinal)];
        Assert.DoesNotContain("#focus(", closeBranch);                          // the X closes without switching to the window
        Assert.Contains("this.#askRemote('close', e)", rowAct);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(desk, @"postMessage\("));      // the one answer to a frame (#tell, decision 873); a remote row of the host still goes out as the desk-remote event
    }
}
