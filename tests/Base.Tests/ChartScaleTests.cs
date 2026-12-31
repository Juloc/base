using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A chart of lines may start close to its values, any chart with an axis may show target lines, and a series may take a category colour (decision 922).</summary>
public class ChartScaleTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(IComponent c, string language = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "test-token", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static ChartPoint[] Days(params double[] values) => values.Select((v, i) => new ChartPoint("D" + i, [v])).ToArray();

    private static Chart Lines(ChartPoint[] points, ChartScale? scale = null, params ChartTarget[] targets) =>
        new("w", [new("Weight")], points) { Kind = ChartKind.Lines, Scale = scale, Targets = targets };

    private static double[] Numbers(string html, string pattern) => Regex.Matches(html, pattern).Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();

    private static string[] YLabels(string html) => Regex.Matches(html, "<span class=\"ch-y-\\d+\">([^<]*)</span>").Select(m => m.Groups[1].Value).ToArray();

    private static double[] LabelBaselines(string html) => Numbers(html, "<text x=\"[^\"]*\" y=\"([^\"]+)\"");

    [Theory]
    [InlineData(80, 84.3, false, 79.5, 85.5)]
    [InlineData(80, 80, true, 76, 84)]
    [InlineData(0, 0, true, 0, 4)]
    [InlineData(-12, -3, true, -16, 0)]
    [InlineData(1, 2, true, 0, 4)]
    public void The_scale_close_to_the_values_has_round_steps(double low, double high, bool whole, double from, double to)
    {
        var scale = ChartMath.CloseScale(low, high, whole);
        Assert.Equal(from, scale.From, 9);
        Assert.Equal(to, scale.To, 9);
    }

    [Theory]
    [InlineData(1e-9, 3e-9)]
    [InlineData(4e15, 4e15)]
    [InlineData(1e15, 1e15 + 1)]
    [InlineData(-1e200, 1e200)]
    [InlineData(1e-300, 1e-300)]
    [InlineData(-5.5, 7.25)]
    [InlineData(0.01, 900)]
    public void The_scale_holds_huge_tiny_equal_and_negative_values(double low, double high)
    {
        var (from, to) = ChartMath.CloseScale(low, high, false);
        Assert.True(double.IsFinite(from) && double.IsFinite(to) && from <= low && to >= high && to > from, $"{from} {to}");
        if (low >= 0) Assert.True(from >= 0);
    }

    [Fact]
    public void A_course_close_to_its_values_fills_the_plot_and_says_its_numbers()
    {
        var html = Render(Lines(Days(84.3, 82, 80.1), ChartScale.Close, new ChartTarget(80, "Goal")));
        Assert.Equal(["79.5", "81", "82.5", "84", "85.5"], YLabels(html));
        Assert.Contains("Scale from 79.5 to 85.5.", html);
        Assert.Contains("Weight: from 84.3 to 80.1, lowest 80.1, highest 84.3.", html);
        Assert.Contains("Goal: 80 (target line).", html);
        Assert.DoesNotContain("in total", html);
        Assert.Contains("data-goal>Goal</th>", html);
        Assert.Matches("<svg class=\"ch-svg ch-target\"[^>]*><line x1=\"0\" y1=\"91.67%\"", html);
    }

    [Fact]
    public void A_series_with_gaps_ends_and_begins_again_says_no_value_and_leaves_the_scale_alone()
    {
        var no = double.NaN;
        var html = Render(Lines(Days(80, 82, no, 84, no, 83), ChartScale.Close));
        var line = Regex.Match(html, "class=\"ch-layer ch-line [^\"]*\" data-k=\"0\" d=\"([^\"]*)\"").Groups[1].Value;
        Assert.Equal(3, Regex.Matches(line, "M").Count);
        Assert.Equal(2, Regex.Matches(line, "h0").Count);             // the two days alone
        Assert.Equal(4, Regex.Matches(html, "class=\"ch-layer ch-dot").Count);
        Assert.Equal(2, Regex.Matches(html, "<td>no value</td>").Count);
        Assert.Contains("Weight: from 80 to 83, lowest 80, highest 84.", html);
        Assert.Equal(YLabels(Render(Lines(Days(80, 82, 84, 83), ChartScale.Close))), YLabels(html));
        Assert.DoesNotContain("NaN", html);
        var none = Render(Lines(Days(no, no)));
        Assert.Contains("Weight: no value.", none);
        Assert.DoesNotContain("ch-line", none.Replace("ch-lines", ""));
        Assert.DoesNotContain("NaN", none);
    }

    [Fact]
    public void One_place_no_place_and_all_equal_draw()
    {
        Assert.Contains("data-goal", Render(Lines(Days(80), ChartScale.Close, new ChartTarget(80))));
        Assert.DoesNotContain("ch-target", Render(Lines([], ChartScale.Close, new ChartTarget(80))));
        var equal = Render(Lines(Days(80, 80, 80), ChartScale.Close));
        Assert.Equal(["76", "78", "80", "82", "84"], YLabels(equal));
        Assert.DoesNotContain("NaN", equal);
    }

    [Fact]
    public void A_given_scale_is_kept_and_grows_for_what_lies_outside()
    {
        Assert.Equal(["70", "75", "80", "85", "90"], YLabels(Render(Lines(Days(81, 82), ChartScale.Between(70, 90)))));
        var wider = YLabels(Render(Lines(Days(81, 95), ChartScale.Between(70, 90), new ChartTarget(60))));
        Assert.True(double.Parse(wider[0], CultureInfo.InvariantCulture) <= 60 && double.Parse(wider[^1], CultureInfo.InvariantCulture) >= 95);
        Assert.Throws<ArgumentException>(() => ChartScale.Between(5, 5));
        Assert.Throws<ArgumentException>(() => ChartScale.Between(double.NaN, 5));
    }

    [Theory]
    [InlineData(ChartKind.Bars, 0.0026, "0.0026")]
    [InlineData(ChartKind.BarsStacked, 0.0026, "0.0026")]
    [InlineData(ChartKind.BarsHorizontal, 0.0026, "0.0026")]
    [InlineData(ChartKind.Area, 0.0026, "0.0026")]
    [InlineData(ChartKind.Bars, 0.03, "0.03")]
    [InlineData(ChartKind.Bars, 0.026, "0.026")]
    public void Small_values_without_a_scale_get_guides_that_differ(ChartKind kind, double value, string written)
    {
        var html = Render(new Chart("c", [new("S")], [new ChartPoint("a", [value]), new ChartPoint("b", [value / 2])]) { Kind = kind });
        var guides = YLabels(html);
        Assert.Equal(guides.Length, guides.Distinct().Count());
        Assert.DoesNotContain("0", guides);
        Assert.Contains(">" + written + "<", html);
    }

    [Fact]
    public void Values_from_a_tenth_on_are_written_as_before() =>
        Assert.Contains(">2.35<", Render(new Chart("c", [new("S")], [new ChartPoint("a", [2.346])]) { Kind = ChartKind.Bars }));

    [Fact]
    public void Tiny_steps_are_written_with_their_decimals() =>
        Assert.Equal(5, YLabels(Render(Lines(Days(0.000101, 0.000103), ChartScale.Close))).Distinct().Count());

    [Theory]
    [InlineData(ChartKind.Area)]
    [InlineData(ChartKind.Bars)]
    [InlineData(ChartKind.BarsHorizontal)]
    [InlineData(ChartKind.BarsStacked)]
    [InlineData(ChartKind.BarsHorizontalStacked)]
    [InlineData(ChartKind.Donut)]
    public void A_kind_that_adds_up_from_zero_takes_no_scale(ChartKind kind)
    {
        var e = Assert.Throws<ArgumentException>(() => Render(new Chart("b", [new("A")], Days(1, 2)) { Kind = kind, Scale = ChartScale.Close }));
        Assert.Contains("Only a chart of lines", e.Message);
    }

    [Theory]
    [InlineData(ChartKind.Area)]
    [InlineData(ChartKind.Bars)]
    [InlineData(ChartKind.BarsStacked)]
    [InlineData(ChartKind.BarsHorizontal)]
    [InlineData(ChartKind.Lines)]
    public void A_target_above_the_values_is_in_the_picture(ChartKind kind)
    {
        var html = Render(new Chart("t", [new("A")], Days(3, 8)) { Kind = kind, Targets = [new(100, "Limit")] });
        var y = Numbers(html, "<line x1=\"[^\"]*\" y1=\"([0-9.]+)%?\"")[0];
        var x = Numbers(html, "<line x1=\"([0-9.]+)%?\"")[0];
        if (kind == ChartKind.BarsHorizontal) Assert.InRange(x, 50, 100);
        else Assert.InRange(y, 0, 50);
        Assert.Contains("Limit 100</text>", html);
    }

    [Fact]
    public void A_target_needs_an_axis_a_number_and_below_zero_a_scale()
    {
        Assert.Throws<ArgumentException>(() => Render(new Chart("d", [new("A")], Days(1)) { Kind = ChartKind.Donut, Targets = [new(1)] }));
        Assert.Throws<ArgumentException>(() => Render(Lines(Days(1), null, new ChartTarget(double.NaN))));
        Assert.Throws<ArgumentException>(() => Render(Lines(Days(1), null, new ChartTarget(-1))));
        Assert.Throws<ArgumentException>(() => Render(Lines(Days(1), null, [.. Enumerable.Range(0, 7).Select(i => new ChartTarget(i))])));
        Assert.Contains("-1", Render(Lines(Days(-4, 2), ChartScale.Close, new ChartTarget(-1))));
    }

    [Theory]
    [InlineData(100, 80, 80)]
    [InlineData(190, 80, 80.1)]
    [InlineData(190, 0, 0)]
    [InlineData(100, 100, 99.9)]
    [InlineData(400, 50, 50)]
    public void The_names_of_close_targets_stay_apart_and_inside(int height, double a, double b)
    {
        var html = Render(new Chart("k", [new("A")], Days(10, 100)) { Height = height, Targets = [new(a, "First"), new(b, "Second"), new(a, "Third")] });
        var y = LabelBaselines(html).Order().ToArray();
        Assert.Equal(3, y.Length);
        Assert.All(y, v => Assert.InRange(v, 10, height - 3));
        for (var i = 1; i < y.Length; i++) Assert.True(y[i] - y[i - 1] >= 13 - 0.02, string.Join(' ', y));
    }

    [Fact]
    public void A_name_is_encoded_cut_when_long_and_may_be_a_key()
    {
        var html = Render(Lines(Days(1, 2), null, new ChartTarget(1, "<b>\"x\"&"), ChartTarget.Keyed("chart.total", 2), new ChartTarget(2, new string('n', 60))));
        Assert.DoesNotContain("<b>\"x\"", html);
        Assert.Contains("&lt;b&gt;", html);
        Assert.Contains("Total 2</text>", html);
        Assert.Contains(new string('n', 27) + "…</text>", html.Replace("&#x2026;", "…"));
        Assert.Contains(new string('n', 60), html);
        Assert.Contains("Ziel: 2 (Ziellinie).", Render(Lines(Days(1, 2), null, new ChartTarget(2)), "de"));
    }

    [Fact]
    public void A_series_may_take_a_category_colour()
    {
        var html = Render(new Chart("c", [new("A") { Cat = 3 }, new("B", 2), new("C", Tone: "ok") { Cat = 1 }], [new ChartPoint("x", [1, 2, 3])]));
        Assert.Contains("ch-scat3", html);
        Assert.Contains("data-s=\"cat3\"", html);
        Assert.Contains("ch-s2", html);
        Assert.DoesNotContain("ch-scat1", html);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new Chart("c", [new("A") { Cat = 10 }], Days(1))));
        var css = Repo.Read("src", "Base.Ui", "Components", "Chart", "Chart.css");
        for (var i = 0; i <= 9; i++) Assert.Contains($".ch-scat{i} {{ --ch-c: var(--cat-{i}); }}", css);
    }
}
