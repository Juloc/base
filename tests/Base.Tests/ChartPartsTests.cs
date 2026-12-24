using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The width and the scale of columns (decision 1012).</summary>
public class ChartPartsTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(IComponent c, PartForms? app = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null) { Forms = app ?? PartForms.Default };
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Chart Parts(ChartParts look, params double[] values) =>
        new("p", values.Select((_, i) => new ChartSeries("S" + i)).ToArray(), [new ChartPoint("x", values)]) { Kind = ChartKind.Donut, Parts = look };

    private static int Count(string html, string text) => html.Split(text).Length - 1;

    [Theory]
    [InlineData(new double[] { 60, 40 })]
    [InlineData(new double[] { 1, 1, 1 })]
    [InlineData(new double[] { 99, 1 })]
    [InlineData(new double[] { 500, 300, 0, 200, 1 })]
    public void The_parts_add_up_to_the_whole_and_a_small_one_is_still_seen(double[] values)
    {
        var lengths = ChartMath.PartLengths(values, 5);
        Assert.Equal(100, lengths.Sum(), 6);
        Assert.Equal(100, ChartMath.PartShares(values).Sum());
        for (var i = 0; i < values.Length; i++)
            if (values[i] > 0) Assert.True(lengths[i] >= 5 - 1e-9); else Assert.Equal(0, lengths[i]);
    }

    [Fact]
    public void A_whole_of_nothing_has_no_parts()
    {
        Assert.All(ChartMath.PartLengths([0, 0], 5), l => Assert.Equal(0, l));
        Assert.All(ChartMath.PartShares([0, 0]), p => Assert.Equal(0, p));
    }

    [Theory]
    [InlineData(ChartParts.Ring, "class=\"ch-seg ch-s")]
    [InlineData(ChartParts.OpenRing, "class=\"ch-seg ch-s")]
    [InlineData(ChartParts.Groove, "class=\"ch-part ch-s")]
    public void Each_look_draws_a_piece_per_part_but_none_for_nothing_and_one_legend(ChartParts look, string piece)
    {
        var html = Render(Parts(look, 99, 0, 1));
        Assert.Equal(2, Count(html, piece));
        Assert.Equal(3, Count(html, "class=\"ch-key\""));
        Assert.Contains("ch-legend ch-legend-p", html);
        Assert.Contains("<strong>100</strong>", html);
    }

    [Fact]
    public void The_look_is_named_by_the_chart_or_follows_the_form_of_the_ring()
    {
        Assert.Contains("class=\"ch-ring\"", Render(Parts(ChartParts.App, 1, 2)));
        var open = Render(Parts(ChartParts.App, 1, 2), new PartForms(Ring: PartForm.B));
        Assert.Contains("class=\"ch-ring f-b\"", open);
        Assert.Equal(2, Count(open, "class=\"ch-cap "));
        Assert.Contains("stroke=\"url(#p-g0)\"", open);
        Assert.Contains("class=\"ch-ring\"", Render(Parts(ChartParts.Ring, 1, 2), new PartForms(Ring: PartForm.B)));
        Assert.Contains("class=\"ch-groove\"", Render(Parts(ChartParts.Groove, 1, 2)));
    }

    [Theory]
    [InlineData(ChartKind.Bars)]
    [InlineData(ChartKind.BarsStacked)]
    [InlineData(ChartKind.BarsHorizontal)]
    [InlineData(ChartKind.BarsHorizontalStacked)]
    public void One_series_stands_in_grooves_and_several_are_plates_unless_said_else(ChartKind kind)
    {
        Chart Of(int series, PartForm form = PartForm.App) =>
            new("c", Enumerable.Range(0, series).Select(i => new ChartSeries("S" + i)).ToArray(), [new ChartPoint("x", Enumerable.Range(1, series).Select(i => (double)i).ToArray())]) { Kind = kind, Form = form };
        Assert.Contains("f-b", Render(Of(1)));
        Assert.DoesNotContain("f-b", Render(Of(2)));
        Assert.DoesNotContain("f-b", Render(Of(1, PartForm.A)));
        Assert.DoesNotContain("f-b", Render(Of(1), new PartForms(Bars: PartForm.A, Rows: PartForm.A)));
        Assert.Contains("f-b", Render(Of(2, PartForm.B)));
    }

    [Fact]
    public void Only_a_chart_that_asks_marks_its_highest_column()
    {
        Chart Of(bool mark) => new("c", [new("S")], [new ChartPoint("a", [1]), new ChartPoint("b", [3]), new ChartPoint("c", [3])]) { Kind = ChartKind.Bars, MarkHighest = mark };
        Assert.DoesNotContain("ch-peak", Render(Of(false)));
        Assert.Equal(1, Count(Render(Of(true)), "ch-peak"));
    }

    [Theory]
    [InlineData(10, 8)]
    [InlineData(48, 25.92)]
    [InlineData(400, 56)]
    public void A_column_is_as_wide_as_its_place_within_two_bounds(double slot, double width) => Assert.Equal(width, ChartMath.ColumnWidth(slot), 6);

    [Fact]
    public void The_stylesheet_has_the_same_numbers()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "Chart", "ChartForms.css");
        Assert.Contains($"clamp({ChartMath.ColumnMin}px, {ChartMath.ColumnShare * 100}%, {ChartMath.ColumnMax}px)", css);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(19)]
    [InlineData(22)]
    [InlineData(101)]
    [InlineData(0.7)]
    [InlineData(1_000_000)]
    public void The_scale_ends_just_above_the_highest_value_and_its_guides_are_round(double value)
    {
        var top = ChartMath.ColumnTop(value);
        Assert.InRange((top - value) / top, 0.01, 0.15);
        var guides = ChartMath.ColumnGuides(top, value >= 1 && value % 1 == 0);
        Assert.InRange(guides.Length, 1, 5);
        Assert.All(guides, g => Assert.InRange(g, double.Epsilon, top));
        if (value >= 1) Assert.All(guides, g => Assert.Equal(Math.Round(g), g, 6));
    }

    [Fact]
    public void A_chart_of_nothing_has_the_scale_to_four()
    {
        Assert.Equal(4, ChartMath.ColumnTop(0));
        Assert.Equal([1, 2, 3, 4], ChartMath.ColumnGuides(4, true));
    }
}
