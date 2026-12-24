using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The cards of an overview (decision 986): the well with its head, rows, foot and empty words, the grid, and the flag in the place of a row's tile.</summary>
public class RowWellTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static (string Html, IReadOnlyList<string> Files) Render(IComponent c)
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, uses);
        c.Write(ref h);
        return (Encoding.UTF8.GetString(buffer.WrittenSpan), uses.Files);
    }

    private static ListRow Row(string name) => new(new Lead(Ic.Shield), new Text(name), null);

    [Fact]
    public void A_well_has_its_title_as_a_heading_and_its_rows_in_a_list()
    {
        var (html, files) = Render(new RowWell("catalog.nav.open", [Row("one"), Row("two")]));
        Assert.Contains("<h2 class=\"ct\">", html);
        Assert.Contains("<ul class=\"list ur-list\">", html);
        Assert.Contains("one", html); Assert.Contains("two", html);
        Assert.DoesNotContain("rw-foot", html);
        Assert.Contains("c/RowWell.css", files);
    }

    [Fact]
    public void With_a_head_the_title_is_the_name_for_a_screen_reader()
    {
        var html = Render(new RowWell("catalog.nav.open", [Row("one")]) { Head = new Text("head") }).Html;
        Assert.Contains("aria-label=", html);
        Assert.DoesNotContain("<h2", html);
    }

    [Fact]
    public void Without_rows_no_list_is_written_but_the_words_for_it()
    {
        var html = Render(new RowWell("catalog.nav.open", []) { Empty = new Text("Nothing yet.") }).Html;
        Assert.DoesNotContain("<ul", html);
        Assert.Contains("Nothing yet.", html);
    }

    [Fact]
    public void The_number_of_rows_with_little_room_is_a_class_and_has_limits()
    {
        var html = Render(new RowWell("catalog.nav.open", [Row("one")]) { OnPhone = 3, InPairs = 4 }).Html;
        Assert.Contains("rw-p3", html); Assert.Contains("rw-m4", html);
        Assert.Throws<ArgumentException>(() => Render(new RowWell("catalog.nav.open", [Row("one")]) { OnPhone = 1 }));
        Assert.Throws<ArgumentException>(() => Render(new RowWell("catalog.nav.open", [Row("one")]) { InPairs = 7 }));
    }

    [Fact]
    public void A_known_country_shows_its_flag_and_an_unknown_one_the_icon()
    {
        Assert.Contains("flag-lead", Render(new FlagLead(" DE ", Ic.Shield)).Html);
        foreach (var code in new[] { null, "", "zz" })
            Assert.Equal(Render(new Lead(Ic.Shield)).Html, Render(new FlagLead(code, Ic.Shield)).Html);
    }

    [Fact]
    public void A_grid_holds_its_panels_in_order()
    {
        var html = Render(new PanelGrid(new Text("first"), new Text("second"))).Html;
        Assert.StartsWith("<div class=\"panel-grid\"><div class=\"panel-grid-in\">", html);
        Assert.True(html.IndexOf("first", StringComparison.Ordinal) < html.IndexOf("second", StringComparison.Ordinal));
    }
}
