using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A chart that sets no scale, target or category colour writes byte for byte what it wrote before them (decision 922); only the sentence of a chart of lines has other words. The hashes were taken from the code before the change.</summary>
public class ChartUnchangedTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    [Theory]
    [InlineData(ChartKind.Area, "e4b0e551e7ef245ec240c522596ae6f2")]
    [InlineData(ChartKind.Bars, "c70541bff2a3aae3f8a2703a5eaefc93")]
    [InlineData(ChartKind.BarsHorizontal, "31c0b05f95b51d23822da7aa13784795")]
    [InlineData(ChartKind.BarsStacked, "14474ec4e4b2998a7214f829eaa8123b")]
    [InlineData(ChartKind.BarsHorizontalStacked, "dbc391c52a5a137aa34150f68ac6c197")]
    [InlineData(ChartKind.Lines, "304cbdd20734523118777ed953f8e9ff")]
    [InlineData(ChartKind.Donut, "f643cbe29c726b0f6280290221cc7a74")]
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
