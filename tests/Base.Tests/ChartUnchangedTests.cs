using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A chart that sets no scale, target or category colour writes byte for byte what it wrote before them (decision 922); only the sentence of a chart of lines has other words. The hashes of every kind but Lines were taken again with the drawn forms of decision 953 (the marks are written differently); Lines has the hash it had. Columns have the guides and the scale, the donut the parts of decision 1012.</summary>
public class ChartUnchangedTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    [Theory]
    [InlineData(ChartKind.Area, "68b02237fa812bd2561f942cb4fc4d3c")]
    [InlineData(ChartKind.Bars, "b4ec8a1ddcdb741ce437f055abe68771")]
    [InlineData(ChartKind.BarsHorizontal, "07726d7edcf121e28df34bcaff4942b3")]
    [InlineData(ChartKind.BarsStacked, "a03abcd598acd25bd92441adcfee1c31")]
    [InlineData(ChartKind.BarsHorizontalStacked, "a891ecfc7a6cd6e6f8ffd60b497b38f8")]
    [InlineData(ChartKind.Lines, "adda8f0484713a4a95c126573544ce9e")]
    [InlineData(ChartKind.Donut, "0f094fa5230913fd5c0cf7c54f4b18f0")]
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
