using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>Columns for very wide content (decision 938): the markup, the plain row unchanged, and the chart that grows with the window.</summary>
public class VeryWideTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_row_without_the_option_is_written_as_before_and_with_it_stands_in_a_container_in_the_order_given()
    {
        Assert.Equal("<div class=\"panel-row\"><div class=\"panel-row-item w2\">a</div><div class=\"panel-row-item w1\">b</div></div>", Render(new PanelRow((2, new Text("a")), (1, new Text("b")))));
        Assert.Equal("<div class=\"panel-wide\"><div class=\"panel-row very-wide\"><div class=\"panel-row-item w2\">a</div><div class=\"panel-row-item w1\">b</div></div></div>",
            Render(new PanelRow((2, new Text("a")), (1, new Text("b"))) { VeryWide = true }));
        Assert.Throws<ArgumentException>(() => Render(new PanelRow((1, new Text("a"))) { VeryWide = true }));
        Assert.Throws<ArgumentException>(() => Render(new PanelRow((1, new Text("a")), (1, new Text("b")), (1, new Text("c")), (1, new Text("d"))) { VeryWide = true }));
    }

    [Fact]
    public void A_growing_chart_says_so_on_its_plot_and_places_a_target_name_in_percent()
    {
        Chart Make(bool grow) => new("u", [new("A")], [new("P1", [10]), new("P2", [30])]) { Kind = ChartKind.Bars, Targets = [ChartTarget.Keyed("chart.goal", 20)], Grow = grow };
        var plain = Render(Make(false));
        Assert.DoesNotContain("ch-grow", plain);
        Assert.DoesNotContain(" dy=", plain);
        var grown = Render(Make(true));
        Assert.Contains("class=\"ch-plot ch-grow\"", grown);
        Assert.Matches("<text x=\"6\" y=\"[0-9.]+%\" dy=\"-?[0-9.]+\">", grown);
    }
}
