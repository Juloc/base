using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>Computed values in a chart of bars (decision 936): hatched, a key in the legend, the word in the table (which the tip reads). A chart without a mark is covered by <see cref="ChartUnchangedTests"/>.</summary>
public class ChartComputedTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(Chart chart, string language = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "test-token", null, null);
        chart.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Chart Bars(ChartKind kind, params ChartPoint[] points) => new("u", [new("A"), new("B")], points) { Kind = kind };

    [Theory]
    [InlineData(ChartKind.Bars)]
    [InlineData(ChartKind.BarsStacked)]
    public void A_marked_place_is_hatched_on_its_bar_and_said_in_the_table_and_the_legend(ChartKind kind)
    {
        var html = Render(Bars(kind, new("P1", [10, 20]), new("P2", [30, 40]) { Computed = true }));
        var groups = Regex.Matches(html, "<g class=\"ch-layer\" data-k=\"(\\d)\"><rect x=\"([^\"]+)%\"");
        Assert.Equal(["0", "1"], groups.Select(g => g.Groups[1].Value));
        Assert.Contains("fill=\"url(#u-hatch)\"", html);
        // each hatch rect stands on its bar (the same numbers, in percent)
        foreach (Match g in groups) Assert.Contains($"class=\"ch-layer ch-bar ch-s{g.Groups[1].Value}\" data-k=\"{g.Groups[1].Value}\" x=\"{g.Groups[2].Value}\"", html);
        Assert.Contains("<i class=\"ch-swatch ch-computed\"></i>computed</span>", html);
        Assert.Contains("<td>30 (computed)</td><td>40 (computed)</td>", html);
        Assert.Contains("<td>10</td><td>20</td>", html);
        if (kind == ChartKind.BarsStacked) Assert.Contains("<td>70 (computed)</td>", html);
    }

    [Fact]
    public void Only_the_named_series_is_marked_and_the_page_may_say_estimated_in_its_language()
    {
        var chart = new Chart("u", [new("A"), new("B")], [new("P1", [10, 20]) { ComputedSeries = [1] }]) { Kind = ChartKind.BarsStacked, ComputedKey = "chart.goal" };
        var html = Render(chart, "de");
        Assert.Contains("<td>10</td><td>20 (Ziel)</td><td>30 (Ziel)</td>", html);
        Assert.Single(Regex.Matches(html, "<g class=\"ch-layer\""));
        Assert.Contains("<i class=\"ch-swatch ch-computed\"></i>Ziel</span>", html);
    }

    [Fact]
    public void Another_kind_or_a_series_that_is_not_there_throws()
    {
        foreach (var kind in new[] { ChartKind.Area, ChartKind.Lines, ChartKind.Donut, ChartKind.BarsHorizontal, ChartKind.BarsHorizontalStacked })
            Assert.Throws<ArgumentException>(() => Render(Bars(kind, new ChartPoint("P", [1, 2]) { Computed = true })));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(Bars(ChartKind.Bars, new ChartPoint("P", [1, 2]) { ComputedSeries = [2] })));
    }
}
