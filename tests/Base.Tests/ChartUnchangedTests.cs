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
    [InlineData(ChartKind.Area, "5d7f7342de6c0d4e32463284464ed224")]
    [InlineData(ChartKind.Bars, "e6af0b50615c44e3a8a25a1f6a997a82")]
    [InlineData(ChartKind.BarsHorizontal, "07726d7edcf121e28df34bcaff4942b3")]
    [InlineData(ChartKind.BarsStacked, "7fb9175a7f8f468f41aa16c296222f16")]
    [InlineData(ChartKind.BarsHorizontalStacked, "a891ecfc7a6cd6e6f8ffd60b497b38f8")]
    [InlineData(ChartKind.Lines, "9ce17bb3fd56806ee4588abf1552af18")]
    [InlineData(ChartKind.Donut, "6e7ed71a6888ed711d7c35beb1b733f2")]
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
