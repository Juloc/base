using Base.Ui;

namespace Base.Tests;

/// <summary>Record cards, reports, cell texts and the one-line table (decision 1148).</summary>
public class RecordPartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("nav", "Nav"), ("n", "Routes"), ("col", "Routes"), ("row.back", "Back"), ("table.resize", "r"), ("table.actions", "a"), ("table.row_menu", "m"), ("table.details", "d")]));

    [Fact]
    public void A_record_card_is_a_fold_card_that_says_whether_it_is_off_and_encodes_its_name()
    {
        var html = Render(new RecordCard("<x>") { Off = true, Numbers = [new(new Text("1"), "n", "/a")], Columns = [new("col", new CardLine(new Text("<y>")) { Href = "/b" })] });
        Assert.Contains("class=\"panel fold-card record record-off\"", html);
        Assert.Contains("<a class=\"rec-num\" href=\"/a\">", html);
        Assert.DoesNotContain("<x>", html);
        Assert.DoesNotContain("<y>", html);
        Assert.DoesNotContain("record-off", Render(new RecordCard("a")));
    }

    [Fact]
    public void A_name_of_a_tree_is_indented_and_its_fold_key_is_a_link()
    {
        var html = Render(new TreeName(new Text("<docs>")) { Depth = 2, Href = "https://example.com", Below = ("/x?closed=1", "n", 3, true) });
        Assert.Contains("class=\"tree-cell d2\"", html);
        Assert.Contains("rel=\"noopener noreferrer\"", html);
        Assert.Contains("class=\"tree-fold\" href=\"/x?closed=1\"", html);
        Assert.DoesNotContain("<docs>", html);
    }

    [Fact]
    public void A_report_marks_the_spare_tab_and_the_bar_only_writes_what_is_chosen()
    {
        var tabs = new Tabs("nav", new NavLink("/a", "n", true) { Spare = true }) { Fit = true };
        var html = Render(tabs);
        Assert.Contains("class=\"tabbar fit swipe\"", html);
        Assert.Contains("class=\"tabbar-item spare\"", html);
        Assert.DoesNotContain("report-chosen", Render(new ReportBar(new Text("t"), new Text("k"), [])));
        Assert.Contains("class=\"tag-row keeps-wrap\"", Render(new TagRow(TagRow.Extra(new Text("a"))) { Wraps = true }));
    }

    [Fact]
    public void A_narrow_row_is_written_hidden_and_a_plain_line_has_no_plate()
    {
        Assert.Contains("class=\"narrow-row\" hidden", Render(new NarrowRow(new Text("x")) { Data = [("data-q", "1")] }));
        Assert.Contains("class=\"quiet-plate\"", Render(new QuietLine("shield", new Text("x")) { Plate = true }));
        Assert.DoesNotContain("quiet-plate", Render(new QuietLine("shield", new Text("x"))));
    }

    [Fact]
    public void A_table_says_that_its_rows_are_one_line_only_when_asked()
    {
        static Table<string> Of(bool one) => new(["a"], [new("col", static (ref Html h, string s) => h.Text(s)) { Width = one ? ColumnWidth.Address : ColumnWidth.Auto, PhoneKeep = one }, new("col", static (ref Html h, string s) => h.Text(s)) { PhoneKeep = one }], "n") { Explorer = true, LabelKey = "n", OneLineRows = one, SideBySide = one, QuietBar = one };
        var on = Render(Of(true));
        Assert.Contains("one-line beside", on);
        Assert.Contains("c-w-address", on);
        Assert.Contains("t-keep", on);
        Assert.Contains("quiet-bar", on);
        var off = Render(Of(false));
        Assert.DoesNotContain("one-line", off);
        Assert.DoesNotContain("t-keep", off);
    }
}
