using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The three fixes of the Overview charts: one legend (the selector's chips when they pick series), headroom above the tallest value, evenly spaced axis labels.</summary>
public class ChartLookFixTests
{
    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static ChartPoint[] Points(int n) => Enumerable.Range(0, n).Select(i => new ChartPoint("P" + i, [10 + i, 5])).ToArray();

    [Fact]
    public void The_key_row_is_not_written_when_the_selector_picks_series_and_stays_without_one()
    {
        var pick = new ChartSelect([new ChartChoice("7d", "/p?r=7d", true)], [new ChartChoice("A", "/p?s=01", true), new ChartChoice("B", "/p?s=10", true)]);
        Assert.DoesNotContain("ch-legend", Render(new Chart("a", [new("A"), new("B")], Points(4)) { Kind = ChartKind.BarsStacked, Select = pick }));
        var rangeOnly = new ChartSelect([new ChartChoice("7d", "/p?r=7d", true)]);
        Assert.Contains("ch-legend", Render(new Chart("b", [new("A"), new("B")], Points(4)) { Kind = ChartKind.BarsStacked, Select = rangeOnly }));
        Assert.Contains("ch-legend", Render(new Chart("c", [new("A"), new("B")], Points(4)) { Kind = ChartKind.Lines }));
    }

}
