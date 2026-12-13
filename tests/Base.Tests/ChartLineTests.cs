using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>
/// The line chart (<c>ChartKind.Line</c>, decisions 675 and 676): a scale that holds negative values, a gap that ends the line and is never a zero, a dot for a lone value, a zero line, a band between two lines, a dashed part, lighter places, a chosen place
/// and the address a tap goes to. The picture is the server's; what the script does with the address (Chart.js) is walked in a browser.
/// </summary>
public class ChartLineTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(Chart c, string language = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "test-token", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Chart Line(double[][] values, params ChartSeries[] series)
    {
        if (series.Length == 0) series = [new ChartSeries("A")];
        return new("cl", series, values.Select((v, i) => new ChartPoint("P" + i, v)).ToArray()) { Kind = ChartKind.Line };
    }

    private static List<string> Paths(string html, string cls) => Regex.Matches(html, "<path class=\"([^\"]*)\"[^>]*? d=\"([^\"]*)\"").Where(m => m.Groups[1].Value.Split(' ').Contains(cls)).Select(m => m.Value).ToList();

    private static double[][] Column(params double[] v) => v.Select(x => new[] { x }).ToArray();

    [Fact]
    public void Range_holds_negative_values_in_four_round_steps()
    {
        var (lo, hi, step) = ChartMath.Range(-30, 100);
        Assert.Equal((-40d, 120d, 40d), (lo, hi, step));
        Assert.Equal(4 * step, hi - lo);
        foreach (var (min, max) in new[] { (-1d, 1d), (-5000d, -120d), (-0.3, 0.07), (0d, 9d), (12d, 4000d) })
        {
            var r = ChartMath.Range(min, max);
            Assert.True(r.Lo <= min && r.Hi >= max, $"{min}..{max} lies in {r.Lo}..{r.Hi}");
            Assert.Equal(4 * r.Step, r.Hi - r.Lo, 9);
        }
    }

    [Fact]
    public void Range_of_one_value_is_not_empty()
    {
        foreach (var v in new[] { 0d, 5d, -5d, 1234.5 })
        {
            var (lo, hi, step) = ChartMath.Range(v, v);
            Assert.True(hi > lo && step > 0, $"the range of {v}");
            Assert.True(lo <= v && v <= hi);
        }
    }

    [Fact]
    public void A_gap_ends_the_line_and_is_never_zero()
    {
        var html = Render(Line(Column(10, 20, double.NaN, 30, 40, 50)));
        var lines = Paths(html, "ch-line");
        Assert.Equal(2, lines.Count);                                   // 10, 20 and 30, 40, 50: two stretches, not one that dips to 0
        Assert.StartsWith("<path class=\"ch-layer ch-line", lines[0]);
        Assert.Contains("M0 ", lines[0]);
        Assert.DoesNotContain(" 100\"", lines[0]);                      // the y of a 0 on this scale is 100: a gap would end there
        Assert.Contains("<td>–</td>", html);                            // the table says "no figure"
        Assert.Contains("from 10 to 50, lowest 10, highest 50.", html);
        Assert.DoesNotContain("NaN", html);
    }

    [Fact]
    public void A_lone_value_is_a_dot()
    {
        var html = Render(Line(Column(double.NaN, 5, double.NaN)));
        var lines = Paths(html, "ch-line");
        var one = Assert.Single(lines);
        Assert.Matches(@" d=""M50 ([\d.]+)L50 \1""", one);              // a line of no length: the round end of the stroke is the dot
        var single = Paths(Render(Line(Column(7))), "ch-line");        // one place alone is a dot as well
        Assert.Matches(@" d=""M50 ([\d.]+)L50 \1""", Assert.Single(single));
        Assert.Empty(Paths(Render(Line(Column(double.NaN, double.NaN))), "ch-line"));
    }

    [Fact]
    public void Zero_line_only_when_range_crosses_zero()
    {
        Assert.Single(Paths(Render(Line(Column(-5, 10, 4))), "ch-zero"));
        Assert.Empty(Paths(Render(Line(Column(3, 8, 5))), "ch-zero"));                 // from zero: the bottom is 0, nothing below it
        Assert.Empty(Paths(Render(Line(Column(-5, -1, -3))), "ch-zero"));             // the top is 0
        Assert.Empty(Paths(Render(new Chart("cz", [new("A")], [new("a", [100]), new("b", [120])]) { Kind = ChartKind.Line, FromZero = false }), "ch-zero"));
        Assert.Single(Regex.Matches(Render(Line(Column(-5, 10))), @"class=""ch-zero"""));
    }

    [Fact]
    public void Band_only_where_both_edges_have_values()
    {
        var values = new[] { new[] { 1d, 2 }, [2, 3], [3, double.NaN], [4, 5], [5, 6], [6, 7] };
        var html = Render(Line(values, new ChartSeries("Low"), new ChartSeries("High") { BandTo = 0 }));
        Assert.Equal(2, Paths(html, "ch-band").Count);                  // places 0-1 and 3-5; place 2 has no upper edge
        Assert.Single(Paths(html, "ch-line"));                          // the band series is no line
        Assert.Contains("ch-swatch ch-sw-band", html);
        var lone = new[] { new[] { 1d, 2 }, [2, double.NaN], [3, 4], [4, double.NaN] };
        Assert.Empty(Paths(Render(Line(lone, new ChartSeries("L"), new ChartSeries("H") { BandTo = 0 })), "ch-band"));    // a place alone with both edges is no band
        Assert.Throws<ArgumentException>(() => Render(Line(values, new ChartSeries("L") { BandTo = 1 }, new ChartSeries("H") { BandTo = 0 })));      // an edge is a line
        Assert.Throws<ArgumentException>(() => Render(Line(values, new ChartSeries("L"), new ChartSeries("H") { BandTo = 1 })));                       // not to itself
    }

    [Fact]
    public void Dashed_from_the_place_on()
    {
        var chart = Line(Column(1, 2, 3, 4, 5));
        var dashed = new Chart("cd", [new("A")], Enumerable.Range(0, 5).Select(i => new ChartPoint("P" + i, [i + 1.0])).ToArray()) { Kind = ChartKind.Line, DashedFrom = 2 };
        var lines = Paths(Render(dashed), "ch-line");
        Assert.Equal(2, lines.Count);
        Assert.DoesNotContain("ch-dash", lines[0]);                      // the stretch of places 0 to 2 is solid ...
        Assert.Contains("ch-dash", lines[1]);                            // ... from place 2 on it is dashed
        Assert.Empty(Paths(Render(chart), "ch-dash"));
        var faint = new Chart("cf", [new("A")], Enumerable.Range(0, 5).Select(i => new ChartPoint("P" + i, [i + 1.0]) { Faint = i >= 3 }).ToArray()) { Kind = ChartKind.Line };
        var f = Paths(Render(faint), "ch-line");
        Assert.Equal(2, f.Count);
        Assert.DoesNotContain("ch-faint", f[0]);
        Assert.Contains("ch-faint", f[1]);                               // the stretch into a faint place is lighter
        Assert.Single(Paths(Render(new Chart("cc", [new("A")], [new("a", [1]), new("b", [2]), new("c", [3])]) { Kind = ChartKind.Line, Chosen = 1 }), "ch-chosen"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new Chart("cc", [new("A")], [new("a", [1])]) { Kind = ChartKind.Line, Chosen = 1 }));
    }

    [Fact]
    public void NaN_is_refused_by_area_and_bars()
    {
        foreach (var kind in new[] { ChartKind.Area, ChartKind.Bars, ChartKind.BarsHorizontal })
        {
            var chart = new Chart("cn", [new("A")], [new("a", [1]), new("b", [double.NaN])]) { Kind = kind };
            Assert.Throws<ArgumentException>(() => Render(chart));
        }
        Assert.Throws<ArgumentException>(() => Render(new Chart("cn", [new("A")], [new("a", [1])]) { Kind = ChartKind.Bars, Chosen = 0 }));
        Assert.Throws<ArgumentException>(() => Render(Line(Column(1, double.PositiveInfinity))));       // a line has gaps, not infinity
    }

    [Fact]
    public void ChooseAddress_must_be_a_local_path_with_day()
    {
        Chart Make(string? address, bool days = true) => new("cd", [new("A")], Enumerable.Range(0, 3).Select(i => new ChartPoint("P" + i, [i + 1.0]) { Day = days ? new DateOnly(2026, 12, 10 + i) : null }).ToArray()) { Kind = ChartKind.Line, ChooseAddress = address };
        foreach (var bad in new[] { "https://example.com/{day}", "//example.com/{day}", "/\\example.com/{day}", "/a\\b/{day}", "/forecast", "forecast/{day}", "", "/a b/{day}", "javascript:{day}" })
            Assert.Throws<ArgumentException>(() => Render(Make(bad)));
        Assert.Throws<ArgumentException>(() => Render(Make("/forecast?day={day}", days: false)));       // a place without a day has none to go to
        var html = Render(Make("/forecast?day={day}"));
        Assert.Contains("data-choose=\"/forecast?day={day}\"", html);
        Assert.Contains("data-day=\"2026-12-10\"", html);
        Assert.Contains("data-day=\"2026-12-12\"", html);
        Assert.DoesNotContain("data-choose", Render(Make(null)));
    }

    [Fact]
    public void Props_survive_the_day_labels_rewrite()
    {
        Chart Make(bool fromZero) => new("cp", [new("A"), new("B")], Enumerable.Range(0, 6).Select(i => new ChartPoint("fallback" + i, [100 + i * 2.0, 104 + i * 2.0]) { Day = new DateOnly(2026, 12, 1 + i), Faint = i == 5 }).ToArray())
        {
            Kind = ChartKind.Line, FromZero = fromZero, DashedFrom = 3, Chosen = 4, ChooseAddress = "/plan?day={day}",
        };
        var html = Render(Make(false));
        Assert.DoesNotContain("fallback", html);                                      // the labels are the days, written in the language of the page
        Assert.Contains("ch-lines", html);
        Assert.Contains("ch-dash", html);
        Assert.Contains("ch-faint", html);
        Assert.Single(Paths(html, "ch-chosen"));
        Assert.Contains("data-choose=\"/plan?day={day}\"", html);
        Assert.Contains("data-day=\"2026-12-06\"", html);
        var bottom = double.Parse(Regex.Match(html, @"<span class=""ch-y-25"">([\d,.]+)</span>").Groups[1].Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(bottom > 90, "FromZero = false: the scale holds just the values");
        var zero = double.Parse(Regex.Match(Render(Make(true)), @"<span class=""ch-y-25"">([\d,.]+)</span>").Groups[1].Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(zero < 90, "FromZero: the scale reaches down to 0");
    }
}
