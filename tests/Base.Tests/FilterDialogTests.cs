using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The sectioned filter dialog of the draft (FilterSheet.Sections), the side list that scrolls in the middle, and the bold banner title.</summary>
public class FilterDialogTests
{
    private static readonly (string, string)[] Words =
    [
        ("filtersheet.apply", "Apply"), ("filtersheet.reset", "Reset"), ("filtersheet.show", "Show {n} results"), ("filtersheet.groups", "Groups"), ("filtersheet.quick", "Quick picks"), ("filtersheet.from", "From"), ("filtersheet.to", "To"),
        ("filtersheet.without", "Without {name}"), ("filtersheet.legend_with", "with"), ("filtersheet.legend_without", "without"), ("filterbar.range_from", "From"), ("filterbar.range_to", "To"), ("common.close", "Close"),
        ("dropdown.search", "Search"), ("dropdown.nothing", "Nothing found"), ("dropdown.any", "Any"), ("dropdown.chosen", "{n} chosen"), ("t.sheet", "Filters"), ("t.label", "Label"), ("t.genre", "Genres"),
    ];

    private static string R(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words));
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string Css(params string[] path) => File.ReadAllText(Repo.Path_(path));

    private static FilterSheet Sheet() => new("fd", "t.sheet", "/list")
    {
        TitleText = "Filter \u00b7 <Anime>", Keep = [("sort", "new")], ResetHref = "/list", Count = 34,
        Sections =
        [
            new FilterSection("often", "t.label") { Text = "Often", Quick = [new Chip("/list?a=1", null, Text: "Only available")] },
            new FilterSection("avail", "t.label", new FormSegmented("avail", "t.label", FormState.Empty, [new("", "", Text: "All"), new("have", "", Text: "Have")])) { Text = "Availability" },
            new FilterSection("lang", "t.label", new FilterRow(
                new FormSelect("snd", "t.label", FormState.Empty, [new("de", "", Text: "German")]) { Multiple = true, Dropdown = true, Id = "x-snd" },
                new FormSelect("sub", "t.label", FormState.Empty, [new("de", "", Text: "German")]) { Multiple = true, Dropdown = true, Id = "x-sub" })) { Text = "Language" },
            new FilterSection("genres", "t.genre", new FilterGroup("genre", "t.genre", [new("a", null, true, "Action"), new("b", null, false, "Drama", Not: true)], Multi: true, Tri: true)),
            new FilterSection("period", "t.label", new FormRange("y_from", "y_to", "t.label", FormState.Empty, 1960, 2026, 1960, 2026)) { Text = "Period" },
        ],
    };

    [Fact]
    public void The_dialog_is_one_get_form_with_a_hidden_group_list_and_all_groups_one_under_the_other()
    {
        var html = R(Sheet());
        Assert.Contains("<h2 class=\"sheet-title\" id=\"fd-title\">Filter \u00b7 &lt;Anime&gt;</h2>", html);              // a title of the data, escaped
        Assert.Contains("class=\"filter-form filter-sections\"", html);
        Assert.Contains("method=\"get\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"sort\" value=\"new\">", html);
        // the list of the groups: buttons (a link to a place in the sheet would close it), written shown; without script the stylesheet leaves it out
        var nav = html[html.IndexOf("<nav class=\"filter-nav\"", StringComparison.Ordinal)..html.IndexOf("class=\"filter-main\"", StringComparison.Ordinal)];
        Assert.DoesNotContain(" hidden", nav);
        Assert.Equal(5, nav.Split("class=\"filter-nav-item\"").Length - 1);
        Assert.Contains("data-to=\"fd-avail\"", nav);
        Assert.DoesNotContain("<a ", nav);
        Assert.DoesNotContain("href=\"#fd-", html);
        // every group is a section with its heading, in the order given, all in the one column
        foreach (var id in new[] { "often", "avail", "lang", "genres", "period" }) Assert.Equal(1, html.Split("<section class=\"filter-section\" id=\"fd-" + id + "\"").Length - 1);
        Assert.Equal(5, html.Split("class=\"filter-heading\"").Length - 1);
        Assert.True(html.IndexOf("id=\"fd-often\"", StringComparison.Ordinal) < html.IndexOf("id=\"fd-period\"", StringComparison.Ordinal));
        var main = html[html.IndexOf("class=\"filter-main\"", StringComparison.Ordinal)..];
        Assert.True(main.IndexOf("Only available", StringComparison.Ordinal) < main.IndexOf("type=\"radio\"", StringComparison.Ordinal));        // the quick picks (chips) before the exact control
        Assert.Contains("class=\"mini\"", main);                                                                                        // a segmented choice
        Assert.Contains("class=\"filter-row\"", main);
        Assert.Equal(2, main.Split("<b-dropdown").Length - 1);                                                                          // side by side, multi-choice dropdowns
        Assert.Equal(2, main.Split(" multiple").Length - 1);
        Assert.Contains("class=\"rr\"", main);                                                                                          // the range with From and To
        Assert.Contains("name=\"y_from\"", main);
        Assert.Contains("name=\"y_to\"", main);
        Assert.Contains("<b-filter>", html);
        Assert.DoesNotContain("style=", html);
        // the foot: Reset neutral, the count on the accent button
        var foot = html[html.IndexOf("filter-foot", StringComparison.Ordinal)..];
        Assert.Contains("btn neutral", foot);
        Assert.Contains("href=\"/list\"", foot);
        Assert.Contains("Show 34 results", foot);
        Assert.Contains("btn go", foot);
        Assert.Contains("Apply", R(new FilterSheet("f2", "t.sheet", "/list") { Sections = [new FilterSection("a", "t.label")] }));          // no count: "Apply"
        Assert.Throws<ArgumentException>(() => R(new FilterSheet("f3", "t.sheet", "/list") { Sections = [new FilterSection("A b", "t.label")] }));
    }

    [Fact]
    public void A_group_with_tri_is_a_pair_per_option_with_a_legend_and_the_old_sheet_is_unchanged()
    {
        var html = R(Sheet());
        Assert.Equal(2, html.Split("<span class=\"chip-pair\">").Length - 1);
        Assert.Contains("name=\"genre\" value=\"a\" checked", html);                      // with
        Assert.Contains("name=\"genre_not\" value=\"b\" checked", html);                  // without
        Assert.Matches("filter-legend-with\">.*#check.*with<", html);        // a sign with an icon, no dot (the owner, 23 Dec)
        Assert.Matches("filter-legend-without\">.*#x.*without<", html);
        Assert.Contains("Without Drama", html);
        var old = R(new FilterSheet("f", "t.sheet", "/list", new FilterGroup("tag", "t.label", [new("a", null, false, "A")], Multi: true, Exclude: true)));
        Assert.DoesNotContain("chip-pair", old);
        Assert.DoesNotContain("filter-sections", old);
        Assert.DoesNotContain("filter-legend", old);
        Assert.Contains("chip-not", old);
    }

    [Fact]
    public void The_dialog_has_one_text_style_chips_that_only_change_their_fill_and_a_script_that_lists_scrolls_and_cycles()
    {
        var css = Css("src", "Base.Ui", "Components", "FilterSheet", "FilterSheet.css") + Css("src", "Base.Ui", "Components", "Sheet", "Sheet.css");       // the sheet and its foot are the dialog's
        Assert.Contains("font: 500 var(--text-s)/1.3 var(--font); }", css);                                    // the one style of the dialog
        // one chip look (Chips.css, the owner's look of one part): the dialog gives a chip no look of its own, only the state "without" of its pair, in the chip's folder
        Assert.DoesNotMatch(@"\.filter-sections \.chip[^-{]*\{[^}]*(background|border|font|box-shadow)", css);
        Assert.Contains(".chip-pair:has(.chip-not input:checked) > .chip:first-child { background: var(--danger-soft);", Css("src", "Base.Ui", "Components", "Chips", "Chips.css"));
        Assert.Contains("grid-template-columns: 12rem minmax(0, 1fr)", css);                                      // wide: the list left, the column right
        Assert.Contains("width: min(940px, calc(100vw - 48px))", css);
        Assert.Contains(".qa-card:has(.filter-sections) { height: calc(100dvh - var(--s5)); max-height: none; }", css);        // a phone: a full-height sheet
        Assert.Contains("grid-template-areas: \"nav\" \"main\" \"foot\"", css);                                      // a phone: the list a row on top
        Assert.Contains("@media (scripting: none) { .filter-nav { display: none; }", css);     // the list of the groups is written by the server and only a page without script leaves it out
        Assert.Contains("@media (scripting: enabled) { b-filter .chip-pair > .chip-not { display: none; } }", Css("src", "Base.Ui", "Components", "Chips", "Chips.css"));     // with the chips: their layer is later than this one's (decision 1164)
        var js = Css("src", "Base.Ui", "Components", "FilterSheet", "FilterSheet.js");
        Assert.Contains("main.scrollTo(", js);
        Assert.Contains("prefers-reduced-motion", js);
        Assert.Contains("aria-current", js);
        Assert.Contains("ResizeObserver", js);
        Assert.Contains("notBox.checked = true", js);
    }

    [Fact]
    public void In_the_dialog_a_segmented_choice_is_inline_the_range_knobs_stand_inside_and_the_controls_are_slim_with_a_mouse()
    {
        var css = Css("src", "Base.Ui", "Components", "FilterSheet", "FilterSheet.css") + Css("src", "Base.Ui", "Components", "Sheet", "Sheet.css");       // the sheet and its foot are the dialog's
        Assert.Contains(".filter-sections .mini { display: inline-grid;", css);
        Assert.Contains("width: fit-content;", css);
        Assert.Contains(".filter-sections .rr-track { margin-inline: 22px; }", css);                    // half a knob box (44 px) on each side
        Assert.Contains(".filter-sections .rr-rail { left: 0; right: 0; }", css);
        Assert.DoesNotMatch(@":is\([^)]*\.(select|input|dd-button)[^)]*\) \{[^}]*height", css);     // the field's height is the field's own (one look per part)
    }

    [Fact]
    public void The_wide_side_list_scrolls_its_places_and_keeps_its_foot_in_the_window()
    {
        var css = Css("src", "Base.Ui", "Styles", "legacy.css");
        Assert.Contains(".side .nav:not(.nav-foot) { flex: 1 1 auto; min-height: 0; margin-inline: -4px; padding-inline: 4px; overflow: hidden auto;", css);
        Assert.Contains(".side .nav-foot { flex: none; }", css);
        Assert.Contains("position: sticky; top: 0; height: 100dvh;", css);                // as high as the window
        var kit = Repo.AllCss();
        Assert.Contains(".side .nav:not(.nav-foot) { flex: 1 1 auto; min-height: 0; margin-inline: -4px; padding-inline: 4px; overflow: hidden auto;", kit);
    }

    [Fact]
    public void The_banner_title_is_bold()
    {
        var css = Css("src", "Base.Ui", "Components", "Media", "Media.css");
        Assert.Contains(".media-hero h2 { font-weight: 700;", css);
    }

    [Fact]
    public void The_narrow_side_list_is_an_opt_in_look_step_that_other_pages_do_not_see()
    {
        Assert.Equal(Side.Wide, Look.Default.Side);
        Assert.Equal("narrow", Look.Word(Side.Narrow));
        var css = Css("src", "Base.Ui", "Components", "TopBar", "TopBar.css");
        Assert.Contains(":root[data-side=\"narrow\"] { --side-w: 197px; }", css);
        Assert.Contains(":root[data-side=\"narrow\"] .shell-main { padding-inline: 22px 32px; }", css);
        Assert.Contains(":root[data-side=\"narrow\"] .side .nav-item:not(.nav-area) { height: 37px; }", css);
        Assert.Contains(":root[data-side=\"narrow\"] .side .nav-item .icon { width: 18px; height: 18px; }", css);
    }
}
