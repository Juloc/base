using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>The line editor and the suggestion card of the base: what the reader of the lines does with a post (pure logic), and what the card writes in each of its states.</summary>
public class LinePartsTests
{
    private static readonly (string, string)[] Words =
    [
        ("t.label", "Items"), ("t.name", "Item"), ("t.qty", "Qty"), ("t.amount", "Amount"), ("t.kind", "Kind"), ("t.item", "Item"), ("t.disc", "Discount"), ("t.q", "Is it this one?"),
        ("lineeditor.add", "Add line"), ("lineeditor.up", "Up"), ("lineeditor.down", "Down"), ("lineeditor.remove", "Remove line"), ("lineeditor.remove_tick", "Remove"), ("lineeditor.moved", "Moved to {n}"), ("lineeditor.sum", "Sum"),
        ("lineeditor.more", "More columns"), ("lineeditor.less", "Fewer columns"), ("strip.forward", "Forward"), ("strip.remove", "Take out"),
        ("drop.refused", "Not {name}"), ("drop.remove", "Remove"), ("drop.size_b", "{n} B"), ("drop.size_k", "{n} kB"), ("drop.size_m", "{n} MB"), ("drop.upload", "Send"), ("drop.choose", "Choose"),
        ("suggest.yes", "Yes"), ("suggest.search", "Find another"), ("suggest.pick", "This one"), ("suggest.none", "Nothing found."), ("suggest.not_connected", "Not connected."),
        ("suggest.fit_good", "Good match"), ("suggest.fit_maybe", "Maybe"), ("t.cash", "Paid in cash"), ("form.error.invalid", "Invalid"),
    ];

    private static string R(IComponent c, string? token = null, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), token, uses: uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static FormData Post(params (string Name, string Value)[] fields) =>
        new(new FormCollection(fields.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => new StringValues(g.Select(f => f.Value).ToArray()))));

    private static readonly LineColumn[] Columns =
    [
        new("name", "t.name", MaxLength: 40, Wide: true),
        new("qty", "t.qty", LineKind.Number, 12, Start: "1"),
        new("amount", "t.amount", LineKind.Money, 16),
    ];

    private static (string, string)[] Row(int i, string name, string qty, string amount, string? order = null, bool remove = false)
    {
        var p = "l" + i + "_";
        var fields = new List<(string, string)> { (p + "name", name), (p + "qty", qty), (p + "amount", amount) };
        if (order is not null) fields.Add((p + "o", order));
        if (remove) fields.Add((p + "x", "1"));
        return [.. fields];
    }

    private static FormData Rows(params (string, string)[][] rows) => Post([.. rows.SelectMany(r => r)]);

    // ---- the reader ----

    [Fact]
    public void The_reader_skips_blank_rows_and_removed_rows()
    {
        // row 1 is a spare nobody filled (the start of the quantity does not count), row 3 was ticked out, row 2 only has a quantity that is not the start
        var form = Rows(Row(0, "Milk", "1", "1,09"), Row(1, "", "1", ""), Row(2, "", "2", ""), Row(3, "Bread", "1", "2,00", remove: true), Row(4, " Cheese ", "1", " 3,50 "));
        var rows = LineEditor.Read(form, "l", Columns, 300);
        Assert.Equal([0, 2, 4], rows.Select(r => r.Index));
        Assert.Equal(["Milk", "1", "1,09"], rows[0].Values);
        Assert.Equal(["", "2", ""], rows[1].Values);
        Assert.Equal(["Cheese", "1", "3,50"], rows[2].Values);          // trimmed, as typed otherwise
    }

    [Fact]
    public void The_reader_keeps_the_posted_order_and_a_tie_keeps_the_number_of_the_row()
    {
        var form = Rows(Row(0, "A", "1", "1", order: "3"), Row(1, "B", "1", "1", order: "1"), Row(2, "C", "1", "1", order: "2"), Row(3, "D", "1", "1", order: "2"), Row(4, "E", "1", "1", order: "x"));
        // a row without a valid number takes its place by its own number (5); D ties with C and follows it
        Assert.Equal(["B", "C", "D", "A", "E"], LineEditor.Read(form, "l", Columns, 300).Select(r => r.Values[0]));
        // no position fields at all: the order the rows stand in
        Assert.Equal(["A", "B"], LineEditor.Read(Rows(Row(0, "A", "1", "1"), Row(1, "B", "1", "1")), "l", Columns, 300).Select(r => r.Values[0]));
    }

    [Fact]
    public void The_reader_gives_at_most_max_rows_after_the_order_is_applied()
    {
        var form = Rows(Row(0, "A", "1", "1", order: "3"), Row(1, "B", "1", "1", order: "1"), Row(2, "C", "1", "1", order: "2"));
        Assert.Equal(["B", "C"], LineEditor.Read(form, "l", Columns, 2).Select(r => r.Values[0]));
        Assert.Empty(LineEditor.Read(form, "l", Columns, 0));
        // a form with more rows than max + 50 is cut where the reader stops looking
        var many = Post([.. Enumerable.Range(0, 400).SelectMany(i => Row(i, "n" + i, "1", "1"))]);
        Assert.Equal(300, LineEditor.Read(many, "l", Columns, 300).Count);
    }

    [Fact]
    public void The_reader_ignores_names_it_does_not_know()
    {
        var form = Post([.. Row(0, "Milk", "1", "1,09"), ("l0_colour", "red"), ("m0_name", "Other"), ("x0", "1"), ("l1_zzz", "no row"), ("name", "head"), .. Row(2, "After a gap", "1", "1")]);
        var rows = LineEditor.Read(form, "l", Columns, 300);
        Assert.Single(rows);                                     // row 1 has no field of a column: the read ends there (the rows are counted without a gap)
        Assert.Equal(["Milk", "1", "1,09"], rows[0].Values);
        Assert.Empty(LineEditor.Read(Post(), "l", Columns, 300));
    }

    // ---- the markup ----

    [Fact]
    public void The_editor_writes_one_spare_in_view_the_others_hidden_and_works_without_script()
    {
        var uses = new PageUses();
        var html = R(new LineEditor("l", "t.label", FormState.Empty, Columns, [["Milk", "1", "1,09"]], max: 300) { SumColumn = "amount", SumText = "1,09" }, uses: uses);
        Assert.Equal(["c/LineEditor.css", "c/LineEditor.js"], uses.Files);
        Assert.Contains("name=\"l0_name\" value=\"Milk\"", html);
        Assert.Contains("name=\"l1_qty\" value=\"1\"", html);                   // a spare shows the start of its column
        Assert.Contains("type=\"checkbox\" name=\"l0_x\" value=\"1\"", html);   // the tick "remove" is there without script
        Assert.Contains("name=\"l0_o\"", html);
        // the first spare (row 1) is in view, rows 2 and 3 are hidden (the script shows them)
        Assert.DoesNotMatch("<div class=\"ln-row spare\" hidden>\\s*<input[^>]*name=\"l1_o\"", html);
        Assert.Matches("<div class=\"ln-row spare\" hidden><input[^>]*name=\"l2_o\"", html);
        Assert.Matches("<div class=\"ln-row spare\" hidden><input[^>]*name=\"l3_o\"", html);
        // the page looks the same before and after the script runs: the keys are written, the first row cannot go up and the last one in view not down; the stylesheet leaves them out without script
        Assert.DoesNotMatch("line-(x|move)[^>]* hidden", html);
        Assert.Matches("line-up[^>]* disabled", html[..html.IndexOf("name=\"l1_o\"", StringComparison.Ordinal)]);
        Assert.Matches("line-down[^>]* disabled", html[html.IndexOf("name=\"l1_o\"", StringComparison.Ordinal)..html.IndexOf("name=\"l2_o\"", StringComparison.Ordinal)]);
        Assert.DoesNotContain("name=\"l4_", html);                              // 1 row + 3 spares
        Assert.Contains("lines-foot-sum", html);
        Assert.DoesNotMatch(@"\sstyle=", html);
        Assert.DoesNotMatch(@"\son[a-z]+=", html);
    }

    [Fact]
    public void The_editor_never_writes_more_rows_than_max_and_shows_the_error_at_the_field()
    {
        var html = R(new LineEditor("l", "t.label", FormState.Empty, Columns, [["a", "1", "1"], ["b", "1", "1"]], max: 3));
        Assert.Contains("name=\"l2_name\"", html);
        Assert.DoesNotContain("name=\"l3_name\"", html);
        var failed = FormState.Failed(new Dictionary<string, string> { ["l0_name"] = "Milk", ["l0_qty"] = "1", ["l0_amount"] = "abc" }, new Dictionary<string, string> { ["l0_amount"] = "invalid" }, focus: false);
        var again = R(new LineEditor("l", "t.label", failed, Columns, [], max: 300));
        Assert.Contains("name=\"l0_amount\" value=\"abc\"", again);
        Assert.Matches("<input[^>]*name=\"l0_amount\"[^>]*aria-invalid=\"true\"", again);
        Assert.Contains("id=\"l0_amount-error\"", again);
    }

    [Fact]
    public void A_refused_save_comes_back_in_the_order_the_person_left_the_rows()
    {
        var failed = FormState.Failed(new Dictionary<string, string>
        {
            ["l0_name"] = "Milk", ["l0_amount"] = "abc", ["l0_o"] = "2", ["l1_name"] = "Bread", ["l1_amount"] = "2", ["l1_o"] = "1",
        }, new Dictionary<string, string> { ["l0_amount"] = "invalid" }, focus: false);
        var html = R(new LineEditor("l", "t.label", failed, Columns, [["Milk", "1", "1"], ["Bread", "1", "2"]]));
        var bread = html.IndexOf("name=\"l1_name\"", StringComparison.Ordinal);
        Assert.InRange(bread, 0, html.IndexOf("name=\"l0_name\"", StringComparison.Ordinal));     // the script numbers the rows as they stand, so the move is kept
        Assert.Matches("line-up[^>]* disabled", html[bread..html.IndexOf("name=\"l0_name\"", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Columns_marked_more_are_always_posted_and_open_when_one_of_them_is_wrong()
    {
        LineColumn[] columns = [Columns[0], new("unit", "t.qty", LineKind.Money, 12, More: true), Columns[2]];
        var html = R(new LineEditor("l", "t.label", FormState.Empty, columns, [["Milk", "2", "1"]]));
        Assert.Contains("name=\"l0_unit\" value=\"2\"", html);                 // out of view is not out of the form
        Assert.Matches("<b-lines[^>]* data-fold(?![^>]* data-open)[^>]*>", html);
        Assert.Matches("aria-expanded=\"false\"", html);
        var failed = FormState.Failed(new Dictionary<string, string> { ["l0_name"] = "Milk", ["l0_unit"] = "x", ["l0_amount"] = "1" }, new Dictionary<string, string> { ["l0_unit"] = "invalid" }, focus: false);
        Assert.Matches("<b-lines[^>]* data-open", R(new LineEditor("l", "t.label", failed, columns, [["Milk", "2", "1"]])));
        Assert.DoesNotContain("data-fold", R(new LineEditor("l", "t.label", FormState.Empty, Columns, [["Milk", "1", "1"]])));      // nothing changes for an editor without such a column
    }

    // ---- the strip of pictures ----

    [Fact]
    public void A_strip_shows_only_pictures_of_this_server_and_each_key_is_a_post_with_its_fields()
    {
        var strip = new PageStrip("t.label",
        [
            new StripPage("Photo <1>", "/p/1.webp", "/full#1") { RemoveAction = "/take-out", Fields = [("s", "a")] },
            new StripPage("letter.pdf") { ForwardAction = "/forward", RemoveAction = "/take-out", Fields = [("s", "b")] },
        ]) { Add = new FileDrop("/up", "file") { Tile = true, TitleKey = "t.item" } };
        var html = R(strip, token: "tok");
        Assert.Contains("Photo &lt;1&gt;", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "action=\"/forward\""));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "action=\"/take-out\"").Count);
        Assert.Contains("name=\"s\" value=\"b\"", html);
        Assert.Contains("type=\"file\"", html);
        Assert.Throws<ArgumentException>(() => R(new PageStrip("t.label", [new StripPage("x", "https://example.com/a.png")])));
        Assert.Throws<ArgumentException>(() => R(new PageStrip("t.label", [new StripPage("x", "/a.png", "//example.com")])));
        Assert.Throws<ArgumentException>(() => R(new FileDrop("/up", "file") { Tile = true, FilesAndFolder = true }));
    }

    // ---- the suggestion card ----

    private static readonly Candidate Best = new("b1", "HARDWARE <STORE>", "Checking account", "-86,30", null, SuggestFit.Good, MoneyTone.Out);

    [Fact]
    public void The_main_button_is_a_post_with_the_token_the_hidden_values_and_the_candidate()
    {
        var html = R(new SuggestionCard("t.q", "/r/1/link")
        {
            Best = Best, Others = [new Candidate("b2", "Other", null, "-86,30", null, SuggestFit.Maybe)], Fields = [("receipt", "r-42")], SearchHref = "/r/1/pick", Extra = new SuggestExtra("/r/1/cash", "t.cash", [("receipt", "r-42")]),
        }, token: "tok");
        Assert.Contains("<form method=\"post\" action=\"/r/1/link\">", html);
        Assert.Contains("value=\"tok\"", html);                                          // the session's token travels in every post
        Assert.Contains("<input type=\"hidden\" name=\"receipt\" value=\"r-42\">", html);
        Assert.Contains("<input type=\"hidden\" name=\"candidate\" value=\"b1\">", html);
        Assert.Contains("<input type=\"hidden\" name=\"candidate\" value=\"b2\">", html);  // the small button of another candidate names it
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "value=\"tok\"").Count);   // yes, this one, the extra step: each its own post
        Assert.Contains("action=\"/r/1/cash\"", html);
        Assert.Contains("href=\"/r/1/pick\"", html);                                     // the search is a link
        Assert.Contains("HARDWARE &lt;STORE&gt;", html);                                 // words of the data are encoded
        Assert.Contains("Good match", html);
    }

    [Fact]
    public void No_candidate_and_not_connected_write_no_button_and_no_form()
    {
        var none = R(new SuggestionCard("t.q", "/r/1/link") { SearchHref = "/r/1/pick" }, token: "tok");
        Assert.Contains("Nothing found.", none);
        Assert.DoesNotContain("<button", none);
        Assert.DoesNotContain("<form", none);
        Assert.DoesNotContain("tok", none);
        Assert.Contains("href=\"/r/1/pick\"", none);                                      // only the search link
        var off = R(new SuggestionCard("t.q", "/r/1/link") { Best = Best, SearchHref = "/r/1/pick", Connected = false }, token: "tok");
        Assert.Contains("Not connected.", off);
        Assert.DoesNotContain("<button", off);
        Assert.DoesNotContain("<form", off);
        Assert.DoesNotContain("<a ", off);
        Assert.DoesNotContain("HARDWARE", off);
    }

    // ---- the single choice ----

    [Fact]
    public void A_single_choice_is_radio_buttons_of_one_name_and_the_reader_takes_one_offered_value()
    {
        CheckRow[] rows = [new("a", null, true, "One", Sub: "second", End: "1,00"), new("b", null, false, "Two")];
        var html = R(new CheckList("pick", "t.label", FormState.Empty, rows) { Single = true });
        Assert.Contains("role=\"radiogroup\"", html);
        Assert.Matches("<input type=\"radio\" name=\"pick\" value=\"a\" checked>", html);
        Assert.Matches("<input type=\"radio\" name=\"pick\" value=\"b\">", html);
        Assert.Contains("class=\"rm\">second", html);
        Assert.Equal("b", CheckList.ReadOne(Post(("pick", "zzz"), ("pick", "b")), "pick", rows));      // a forged value is dropped
        Assert.Null(CheckList.ReadOne(Post(("pick", "zzz")), "pick", rows));
        Assert.Null(CheckList.ReadOne(Post(), "pick", rows));
        // the plain list is as it was: check boxes
        var uses = new PageUses();
        var plain = R(new CheckList("days", "t.label", FormState.Empty, [new("mon", null, true, "Mon")]), uses: uses);
        Assert.Contains("type=\"checkbox\"", plain);
        Assert.Empty(uses.Files);
    }
}
