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
    public async Task The_remote_groups_live_fold_and_pin_as_the_model_says() =>
        await NodeRun.Test("desk-groups.test.mjs", TestContext.Current.CancellationToken, "DeskGroups.js", "DeskModel.js", "DeskOpenFilter.js", "ServerMark/ServerMark.js", "Script/dom.js");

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
    public void The_bar_joins_the_lower_edge_for_every_state_that_fills_or_snaps_a_window()
    {
        var css = Read("DeskFlush.css");
        foreach (var state in Base.Ui.DeskWindow.States.Where(x => x is not "normal" and not "min")) Assert.Matches(@"\.d-desk:has\([^{]*\.st-" + state + @"\b[^{]*\{ --bar-m: 0px;", css);          // decision 961: a state that is left out would keep the bar floating
        Assert.DoesNotContain("st-min", css);
        Assert.Contains("--bar-room: calc(var(--bar-now) + 2 * var(--bar-m))", Read("DeskFrame.css"));          // the work area and the menus follow the bar
        Assert.Contains("h.Use(\"c/DeskFrame.css\"); h.Use(\"c/DeskFlush.css\");", Read("DeskFrame.cs"));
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
        var rowAct = desk[desk.IndexOf("#popClick = (e)", StringComparison.Ordinal)..];
        rowAct = rowAct[..rowAct.IndexOf("// a key of the taskbar was pressed", StringComparison.Ordinal)];
        Assert.Contains("closeTarget(entries, ref)", rowAct);
        var closeBranch = rowAct[rowAct.IndexOf("const target = act === 'close'", StringComparison.Ordinal)..];
        closeBranch = closeBranch[..closeBranch.IndexOf("this.#closePop();", StringComparison.Ordinal)];
        Assert.DoesNotContain("#focus(", closeBranch);                          // the X closes without switching to the window
        Assert.Contains("this.#close(w.win)", rowAct);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(desk, @"postMessage\("));      // the one answer to a frame (#tell, decision 902); a remote row of the host still goes out as the desk-remote event
    }

    [Fact]
    public void The_inputs_on_an_app_key_go_through_the_table_and_a_preview_never_moves_or_focuses_a_window()
    {
        var desk = Read("Desk.js");
        var over = desk[desk.IndexOf("#over = (e)", StringComparison.Ordinal)..];
        over = over[..over.IndexOf("#out = (e)", StringComparison.Ordinal)];
        Assert.DoesNotContain("d-keys", over);                                  // the preview over a key is DeskPeek.js (decision 993)
        var peek = Read("DeskPeek.js");
        Assert.Contains("keyInput(event, {", peek);
        Assert.DoesNotMatch(@"(append|prepend|insertBefore|replaceChild|after|before)\((e\.win|p\.win|win)", peek);      // a window that moves in the document loads its frame again
        Assert.DoesNotMatch(@"win(dow)?\.focus\(", peek);
        Assert.Contains("if (!p.win.contains(document.activeElement)) p.win.inert = true;", peek);                     // inert on the window that has the focus would blur its program
        var menus = Read("DeskMenus.cs");
        foreach (var gone in new[] { "#layouts", "#max", "#min", "#full" }) Assert.DoesNotContain($"\"{gone}\"", menus[menus.IndexOf("DockItem(", StringComparison.Ordinal)..menus.IndexOf("The desktop's own menu", StringComparison.Ordinal)]);
    }

    [Fact]
    public void A_stale_row_or_line_does_nothing_because_every_action_is_found_again_by_session_and_window_id()
    {
        var desk = Read("Desk.js");
        Assert.Contains("this.#groups.sessions.has(session)", desk[desk.IndexOf("#launch(session, app)", StringComparison.Ordinal)..]);      // a program is started only while its session is there
        var groups = Read("DeskGroupsView.js");          // a line of a group's menu finds its session and window again (decision 969)
        Assert.Contains("if (!s) { this.#ports.render(); return; }", groups);
        Assert.Contains("if (!w) { this.#ports.render(); return; }", groups);
        Assert.Contains("const target = act === 'close' ? closeTarget(entries, ref) : resolve(entries, ref);", desk);
        Assert.Contains("if (!target) { this.#dock(); return; }", desk);
    }
}
