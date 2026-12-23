using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A chart that sets no scale, target or category colour writes byte for byte what it wrote before them (decision 922); only the sentence of a chart of lines has other words. The hashes of every kind but Lines were taken again with the drawn forms of decision 953 (the marks are written differently); Lines has the hash it had.</summary>
public class ChartUnchangedTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    [Theory]
    [InlineData(ChartKind.Area, "be31c3eea505c752043494f80128b11d")]
    [InlineData(ChartKind.Bars, "7db01d2f6fc3af6f94e36a1069ced0be")]
    [InlineData(ChartKind.BarsHorizontal, "07726d7edcf121e28df34bcaff4942b3")]
    [InlineData(ChartKind.BarsStacked, "52f3f9b76e521a25d8d1eb44638f966b")]
    [InlineData(ChartKind.BarsHorizontalStacked, "a891ecfc7a6cd6e6f8ffd60b497b38f8")]
    [InlineData(ChartKind.Lines, "304cbdd20734523118777ed953f8e9ff")]
    [InlineData(ChartKind.Donut, "4e836c7a481abe94e5fd6ea7e981a92a")]
    public void A_chart_without_the_new_settings_is_written_as_before(ChartKind kind, string hash)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        new Chart("u", [new("A"), new("B", 3), new("C", -1, "warn")], Enumerable.Range(0, 6).Select(i => new ChartPoint("P" + i, [80.5 + i, 3 * i, 7 - i])).ToArray()) { Kind = kind, TitleKey = "chart.total" }.Write(ref h);
        var html = Encoding.UTF8.GetString(buffer.WrittenSpan);
        if (kind == ChartKind.Lines) html = Regex.Replace(html, "(<p class=\"sr-only\" id=\"u-summary\">).*?</p>", "$1</p>");
        Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(html)))[..32]);
    }
}
