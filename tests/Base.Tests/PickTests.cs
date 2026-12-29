using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web.Catalogue;
using static Base.Tests.HtmlWriterTests;

namespace Base.Tests;

/// <summary>The choice lists (decision 1102): what the server writes of <see cref="PickField"/>, <see cref="PickList"/> and <see cref="CheckTree"/>, and the pure part of their script.</summary>
public class PickTests
{
    private static readonly PickRow[] Rows =
    [
        new("food", "Food <b>") { EditHref = "/c/food", AddHref = "/c/new?parent=food" },
        new("bread", "Bread", "food") { EditHref = "/c/bread", AddHref = "/c/new?parent=bread", Sub = "Example Bank" },
        new("bank", "Bank") { Choosable = false },
        new("daily", "Daily", "bank"),
        new("orphan", "Orphan", "gone"),
    ];

    private static TextSet Texts => HtmlWriterTests.Texts(("picklist.search", "Search"), ("picklist.new_in", "New in {name}"), ("picklist.edit", "Edit {name}"), ("picklist.fold", "Fold {name}"), ("picklist.recent", "Recent"),
        ("picklist.nothing", "Nothing"), ("picklist.choose", "Choose"), ("picklist.title", "Choose"), ("picklist.new", "New"), ("common.close", "Close"), ("picklist.gone", "Gone"), ("picklist.clear", "Clear"), ("picklist.apply", "Apply"), ("l", "Category"), ("n", "None"), ("form.error.required", "Please fill this in."), ("form.error.invalid", "Not valid."));

    private static string Write(IComponent part) => Render((ref Html h) => part.Write(ref h), Texts);

    [Fact]
    public void The_list_is_radio_buttons_in_one_tree_that_folds_with_details_and_has_its_keys_at_the_rows()
    {
        var html = Write(new PickList("c", Rows) { Value = "bread", NoneKey = "n" });
        Assert.Equal(5, Regex.Matches(html, "type=\"radio\" name=\"c\"").Count);      // "none", and the four that can be chosen
        Assert.Contains("value=\"bread\" checked>", html);
        Assert.Contains("<details class=\"pf-fold\" open>", html);                       // the chosen one is inside
        Assert.Contains("<details class=\"pf-fold\">", html);
        Assert.Contains("<div class=\"pf-row pf-title\" data-id=\"bank\">", html);
        Assert.Contains("data-id=\"orphan\"", html);
        Assert.Contains("Food &lt;b&gt;", html);
        Assert.DoesNotContain("<b>", html);
        // without a source the keys are links; "New in" closes a group, the lowest row has a plus
        Assert.Contains("<a class=\"btn ghost pf-new-in\" href=\"/c/new?parent=food\">", html);
        Assert.Contains("<a class=\"btn ghost pf-key-add icon-only\" href=\"/c/new?parent=bread\" aria-label=\"New in Bread\">", html);
        Assert.Contains("href=\"/c/food\" aria-label=\"Edit Food &lt;b&gt;\"", html);
        Assert.DoesNotContain("pf-search", html);                                       // under eight rows
        Assert.DoesNotContain("long", html);
        Assert.DoesNotMatch(@"<[^>]+\s(style|on[a-z]+)\s*=", html);
        var laid = Write(new PickList("c", Rows) { Source = "/c/pick" });
        Assert.Contains("data-pf-source=\"/c/pick\"", laid);
        Assert.Contains("<button class=\"btn ghost pf-key-edit icon-only\" type=\"button\" data-pf-card=\"/c/food\"", laid);
    }

    [Fact]
    public void More_than_eleven_top_rows_make_a_long_list_and_from_eight_rows_there_is_a_search()
    {
        PickRow[] Top(int n) => [.. Enumerable.Range(1, n).Select(i => new PickRow("i" + i, "Item " + i))];
        Assert.DoesNotContain("pf-list long", Write(new PickList("c", Top(11))));
        Assert.Contains("pf-list long", Write(new PickList("c", Top(12))));
        Assert.Contains("type=\"search\" data-pf-find", Write(new PickList("c", Top(8))));
        Assert.Equal(40, CatalogueExamples.CategoryRows().Count);
    }

    [Fact]
    public void The_field_shows_the_chosen_row_with_its_parent_and_what_was_typed_wins()
    {
        var html = Write(new PickField("c", "l", FormState.Failed(new Dictionary<string, string> { ["c"] = "bread" }, new Dictionary<string, string> { ["c"] = "required" }), Rows) { Start = "daily", NewHref = "/c/new" });
        Assert.Matches("<span class=\"pf-now\" id=\"pf-c-now\">.*?<span>Bread</span><span class=\"pf-sub\">Food &lt;b&gt;</span>", html);
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Contains("Please fill this in.", html);
        Assert.Contains("<dialog class=\"sheet blocking size-l pf-win\"", html);
        Assert.Contains("href=\"/c/new\"", html);
    }

    [Fact]
    public void A_figure_at_the_end_stands_with_the_name_so_it_can_go_behind_the_second_line()
    {
        PickRow[] rows = [new("a", "A") { Sub = "Bank", End = "1.00" }, new("g", "Group") { End = "9.00" }, new("b", "B", "g")];
        const string valued = "<span class=\"pf-name pf-valued\"><span>A</span><span class=\"pf-end\">1.00</span><span class=\"pf-sub\">Bank</span></span>";
        Assert.Contains(valued, Write(new PickList("c", rows)));
        Assert.Contains(valued, Write(new CheckTree("c", "l", rows)));
        Assert.Contains("<span class=\"pf-name pf-valued\"><span>Group</span><span class=\"pf-end\">9.00</span></span>", Write(new CheckTree("c", "l", rows)));
        Assert.Matches("<span class=\"pf-now\" id=\"pf-c-now\">((?!pf-end).)*</span><svg", Write(new PickField("c", "l", FormState.Empty, rows) { Start = "a" }));
    }

    [Fact]
    public void A_chosen_row_without_a_sign_of_its_own_shows_its_headings_sign_in_the_closed_field()
    {
        PickRow[] rows = [new("n", "Bank") { Choosable = false, Sign = new Text("PLATE") }, new("a", "A", "n") { Icon = "bank" }, new("b", "B", "n") { Sign = new Text("OWN") }];
        var several = Write(new PickManyField("acc", "l", FormState.Empty, rows) { Start = ["a", "b"] });
        var closed = several[..several.IndexOf("<dialog", StringComparison.Ordinal)];
        Assert.Contains("<span class=\"pf-one\">PLATE<span class=\"pf-name\"><span>A</span>", closed);
        Assert.Contains("<span class=\"pf-one\">OWN<span class=\"pf-name\"><span>B</span>", closed);
        Assert.Single(Regex.Matches(several, "data-pf-borrow"));
        var one = Write(new PickField("c", "l", FormState.Empty, rows) { Start = "a" });
        Assert.Contains("id=\"pf-c-now\">PLATE<span class=\"pf-name\"><span>A</span>", one);
        Assert.Single(Regex.Matches(one, "data-pf-borrow"));
    }

    [Fact]
    public void Several_have_the_key_new_under_their_rows_as_the_field_of_one_has_it()
    {
        PickRow[] rows = [new("a", "A")];
        var laid = Write(new PickManyField("acc", "l", FormState.Empty, rows) { NewHref = "/c/new", Source = "/c/rows" });
        Assert.Contains("data-pf-source=\"/c/rows\" data-pf-name=\"acc\"", laid);
        Assert.Contains("<button class=\"btn neutral pf-new\" type=\"button\" data-pf-card=\"/c/new\">", laid);
        Assert.Contains("<a class=\"btn neutral pf-new\" href=\"/c/new\">", Write(new PickManyField("acc", "l", FormState.Empty, rows) { NewHref = "/c/new" }));
        Assert.DoesNotContain("pf-new", Write(new PickManyField("acc", "l", FormState.Empty, rows)));
    }

    [Fact]
    public void The_check_tree_ticks_a_parent_from_its_rows_and_dashes_it_while_only_some_are_ticked()
    {
        PickRow[] rows = [new("g", "Group"), new("a", "A", "g"), new("b", "B", "g"), new("h", "Head") { Choosable = false }, new("c", "C", "h")];
        var some = Write(new CheckTree("row", "l", rows) { ParentName = "group", Selected = ["a", "c"] });
        Assert.Contains("<input class=\"ck-part\" type=\"checkbox\" name=\"group\" value=\"g\"", some);
        Assert.Contains("name=\"row\" value=\"a\" checked", some);
        Assert.DoesNotContain("value=\"b\" checked", some);
        Assert.Contains("<input type=\"checkbox\" aria-label=\"Head\" checked>", some);      // a heading posts nothing
        var all = Write(new CheckTree("row", "l", rows) { Selected = ["a", "b"] });
        Assert.DoesNotContain("ck-part", all);
        Assert.Contains("name=\"row\" value=\"g\" aria-label=\"Group\" checked", all);
        Assert.DoesNotMatch(@"<[^>]+\s(style|on[a-z]+)\s*=", all);
    }

    private static readonly PickRow[] Banked =
    [
        new("north", "North Bank") { Choosable = false }, new("a", "A", "north"), new("b", "B", "north"), new("old", "Old", "north") { Choosable = false },
        new("south", "South Bank") { Choosable = false }, new("c", "C", "south"), new("d", "D", "south"), new("none", "Closed", "south") { Choosable = false },
    ];

    [Fact]
    public void Several_show_three_and_how_many_more_and_a_bank_is_mixed_and_posts_nothing()
    {
        var html = Write(new PickManyField("acc", "l", FormState.Empty, Banked) { Start = ["a", "c", "d"], NoneKey = "n" });
        Assert.Equal(3, Regex.Matches(html, "class=\"pf-one\"").Count);
        Assert.Contains("class=\"pf-more\" hidden>+0<", html);
        Assert.Contains("class=\"pf-empty\" hidden>None<", html);
        Assert.Equal(4, Regex.Matches(html, "type=\"checkbox\" name=\"acc\"").Count);       // the four accounts: the two that cannot be chosen are not offered
        Assert.Contains("<input class=\"ck-part\" type=\"checkbox\" aria-label=\"North Bank\" checked>", html);
        Assert.Contains("<input type=\"checkbox\" aria-label=\"South Bank\" checked>", html);
        Assert.Equal(2, Regex.Matches(html, "<details class=\"ck-fold\" open>").Count);
        Assert.Contains("data-pf-count>3<", html);
        Assert.DoesNotContain("data-pf-gone", html);
        Assert.Contains("data-pf-count>3</span><span data-pf-none hidden>None</span>", html);
        Assert.DoesNotMatch(@"<[^>]+\s(style|on[a-z]+)\s*=", html);
        var none = Write(new PickManyField("acc", "l", FormState.Empty, Banked) { NoneKey = "n" });
        Assert.DoesNotContain("pf-one", none);
        Assert.Contains("<span class=\"pf-empty\">None</span>", none);
        Assert.DoesNotContain("<details class=\"ck-fold\" open>", none);
        Assert.Contains("data-pf-count hidden>0</span><span data-pf-none>None</span>", none);
        var plain = Write(new PickManyField("acc", "l", FormState.Empty, Banked));      // no words of its own: the count, as ever
        Assert.Contains("data-pf-count>0</span>", plain);
        Assert.DoesNotContain("data-pf-none", plain);
    }

    [Fact]
    public void What_was_sent_wins_over_the_start_and_what_can_no_longer_be_chosen_stays_ticked_and_says_so()
    {
        var sent = FormState.Failed(new Dictionary<string, string> { ["acc"] = "b" }, new Dictionary<string, string> { ["acc"] = "invalid" });
        var html = Write(new PickManyField("acc", "l", sent, Banked) { Start = ["a"] });
        Assert.Contains("name=\"acc\" value=\"b\" checked", html);
        Assert.DoesNotContain("value=\"a\" checked", html);
        Assert.Contains("Not valid.", html);

        var kept = Write(new PickManyField("acc", "l", FormState.Empty, Banked) { Start = ["a", "b", "old", "deleted"] });
        Assert.Contains("name=\"acc\" value=\"old\" checked", kept);
        Assert.Contains("name=\"acc\" value=\"deleted\" checked", kept);
        Assert.Equal(2, Regex.Matches(kept, "class=\"ck-item ck-gone\"").Count);
        Assert.Contains("class=\"pf-more\">+1<", kept);
        Assert.Contains("data-pf-gone", kept);
        Assert.Contains(">Gone<", kept);
    }

    [Theory]
    [InlineData("en", "Clear all", "Apply", "No longer available")]
    [InlineData("de", "Alle abwählen", "Übernehmen", "Nicht mehr wählbar")]
    public void Several_have_their_words_in_both_languages(string language, string clear, string apply, string gone)
    {
        var file = File.ReadAllText(Repo.Path_($"src/Base.Ui/Texts/{language}.txt"));
        Assert.Contains($"picklist.clear = {clear}\n", file);
        Assert.Contains($"picklist.apply = {apply}\n", file);
        Assert.Contains($"picklist.gone = {gone}\n", file);
    }

    [Fact]
    public void An_error_code_without_words_says_not_valid_and_does_not_break_the_page()
    {
        PickRow[] rows = [new("a", "A"), new("b", "B")];
        FormState Unknown(string name) => FormState.Failed(new Dictionary<string, string> { [name] = "x" }, new Dictionary<string, string> { [name] = "a_code_nobody_knows" });
        Assert.Contains("Not valid.", Write(new PickField("c", "l", Unknown("c"), rows)));
    }

    [Fact]
    public Task A_field_named_method_does_not_hide_how_the_form_is_sent() => NodeRun.Test("form-method.test.mjs", TestContext.Current.CancellationToken, "Script/dom.js");

    [Fact]
    public Task The_search_and_the_box_over_boxes_are_pure() => NodeRun.Test("pick-match.test.mjs", TestContext.Current.CancellationToken, "PickField/PickMatch.js", "Script/dom.js");
}
