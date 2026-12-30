using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>A chart without a plate and the places of its legend (decision 1152).</summary>
public class ChartPlaceTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Draw(bool bare, ChartLegend legend, bool days = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        new Chart("u", [new("Alpha"), new("Beta", 3)], [new("1", [1, 2]) { Day = days ? new DateOnly(2026, 1, 1) : null }, new("2", [3, 4])]) { Bare = bare, Legend = legend }.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Theory]
    [InlineData(false, ChartLegend.Over, "class=\"panel chart\"", true)]
    [InlineData(true, ChartLegend.Over, "class=\"panel chart ch-bare\"", true)]
    [InlineData(false, ChartLegend.Under, "class=\"panel chart ch-under\"", true)]
    [InlineData(true, ChartLegend.UnderReversed, "class=\"panel chart ch-bare ch-under ch-under-rev\"", true)]
    [InlineData(true, ChartLegend.None, "class=\"panel chart ch-bare\"", false)]
    public void The_chart_says_where_it_stands_and_writes_no_legend_where_none_is_asked(bool bare, ChartLegend legend, string classes, bool keys)
    {
        var html = Draw(bare, legend);
        Assert.Contains(classes, html);
        Assert.Equal(keys, html.Contains("class=\"ch-legend\""));
    }

    [Fact]
    public void Only_a_bare_chart_is_told_to_cut_what_reaches_out()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        new Chart("a", [new("Alpha")], [new("1", [1])]) { Bare = true, Clipped = true }.Write(ref h);
        new Chart("b", [new("Alpha")], [new("1", [1])]) { Clipped = true }.Write(ref h);
        var html = Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.Contains("class=\"panel chart ch-bare ch-clip\" id=\"a\"", html);
        Assert.Contains("class=\"panel chart\" id=\"b\"", html);
    }

    [Fact]
    public void A_chart_of_days_keeps_both_settings() => Assert.Contains("class=\"panel chart ch-bare ch-under\"", Draw(true, ChartLegend.Under, days: true));
}
