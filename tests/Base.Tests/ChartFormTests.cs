using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The forms of the charts and small measures (decision 953): a class for a form that is not the default, the app says its default once, a part may name its own.</summary>
public class ChartFormTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(IComponent c, PartForms? app = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null) { Forms = app ?? PartForms.Default };
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static readonly PartForms AllB = new(PartForm.B, PartForm.B, PartForm.B, PartForm.B, PartForm.B, AreaForm.Band);

    private static Chart Of(ChartKind kind, PartForm form = PartForm.App, AreaForm area = AreaForm.App) =>
        new("c", [new("A"), new("B")], [new ChartPoint("x", [3, 4]), new ChartPoint("y", [0, 1000000])]) { Kind = kind, Form = form, AreaForm = area };

    [Theory]
    [InlineData(ChartKind.Bars)]
    [InlineData(ChartKind.BarsStacked)]
    [InlineData(ChartKind.BarsHorizontal)]
    [InlineData(ChartKind.BarsHorizontalStacked)]
    public void Bars_and_rows_write_one_class_for_form_B_and_none_for_A(ChartKind kind)
    {
        Assert.DoesNotContain("f-b", Render(Of(kind)));
        Assert.Contains("f-b", Render(Of(kind, PartForm.B)));
        Assert.Contains("f-b", Render(Of(kind), AllB));                              // the app's default
        Assert.DoesNotContain("f-b", Render(Of(kind, PartForm.A), AllB));            // the part's own wins
        Assert.DoesNotContain("f-b", Render(Of(kind, (PartForm)9)));                 // an unknown form is the app's, here A
        Assert.DoesNotContain("f-b", Render(Of(kind), new PartForms((PartForm)9, PartForm.App)));
    }

    [Fact]
    public void Columns_and_rows_each_take_their_own_default()
    {
        Assert.Contains("f-b", Render(Of(ChartKind.Bars), new PartForms(Bars: PartForm.B)));
        Assert.DoesNotContain("f-b", Render(Of(ChartKind.BarsHorizontal), new PartForms(Bars: PartForm.B)));
        Assert.Contains("f-b", Render(Of(ChartKind.BarsHorizontal), new PartForms(Rows: PartForm.B)));
    }

    [Fact]
    public void An_area_is_a_plate_unless_the_app_or_the_chart_says_else()
    {
        var plate = Render(Of(ChartKind.Area));
        Assert.Contains("class=\"ch-plate ch-layer", plate);
        Assert.DoesNotContain("f-band", plate);
        Assert.DoesNotContain("f-cols", plate);
        var band = Render(Of(ChartKind.Area, area: AreaForm.Band));
        Assert.Contains("f-band", band);
        Assert.Contains("class=\"ch-band ch-layer", band);
        Assert.DoesNotContain("data-total", band);                                    // a band is not summed
        var columns = Render(Of(ChartKind.Area, area: AreaForm.Columns));
        Assert.Contains("f-cols", columns);
        Assert.Contains("ch-dense", columns);
        Assert.Contains("data-total", columns);
        Assert.Contains("f-band", Render(Of(ChartKind.Area), AllB));
        Assert.Contains("f-cols", Render(Of(ChartKind.Area), new PartForms(Area: AreaForm.Columns)));
        Assert.Contains("class=\"ch-plate", Render(Of(ChartKind.Area), new PartForms(Area: (AreaForm)9)));
        Assert.Contains("class=\"ch-plate", Render(Of(ChartKind.Area, area: AreaForm.Plate), AllB));
    }

    [Fact]
    public void Spark_meter_ring_and_donut_follow_the_app_and_their_own_form()
    {
        Assert.Contains("class=\"spark f-b\"", Render(new Spark([1, 2, 3])));                  // columns in a groove unless said else (decision 1012)
        Assert.Contains("class=\"sp-dot\"", Render(new Spark([1, 2, 3]), new PartForms(Spark: PartForm.A)));
        Assert.DoesNotContain("f-b", Render(new Spark([1, 2, 3]) { Form = PartForm.A }, AllB));

        var meter = Render(new Meter(62, 100));
        Assert.Contains("class=\"meter\"><i class=\"mfill meter-w-62\">", meter);
        var segments = Render(new Meter(62, 100), AllB);
        Assert.Contains("class=\"meter f-b\">", segments);
        Assert.Equal(20, segments.Split("class=\"mseg").Length - 1);
        Assert.Equal(12, segments.Split("class=\"mseg f\"").Length - 1);
        Assert.DoesNotContain("f-b", Render(new Meter(62, 100) { Form = PartForm.A }, AllB));

        Assert.Contains("class=\"dial dial-p-70\"", Render(new Ring(7, 10)));
        Assert.Contains("class=\"dial dial-p-70 f-b\"", Render(new Ring(7, 10), AllB));
        Assert.DoesNotContain("rg-arc", Render(new Ring(0, 10)));                      // nothing is no dot
        var donut = new Chart("d", [new("A")], [new ChartPoint("x", [3])]) { Kind = ChartKind.Donut };
        Assert.Contains("class=\"ch-ring\"", Render(donut));
        Assert.Contains("class=\"ch-ring f-b\"", Render(donut, AllB));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(50, 10)]
    [InlineData(99, 19)]
    [InlineData(100, 20)]
    public void The_segments_of_a_meter_never_lie_about_nothing_or_all(int percent, int filled) => Assert.Equal(filled, Meter.Filled(percent));

    [Fact]
    public void A_stacked_bar_adds_up_and_zero_has_no_piece()
    {
        var html = Render(new Chart("s", [new("A"), new("B"), new("C")], [new ChartPoint("x", [1, 0, 1])]) { Kind = ChartKind.BarsStacked });
        Assert.Equal(2, html.Split("class=\"ch-layer ch-bar").Length - 1);
    }

    [Fact]
    public void The_script_of_a_meter_keeps_the_same_twenty()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "Meter", "Meter.js");
        Assert.Contains("Math.min(19, Math.max(1, Math.round(percent / 5)))", js);
    }
}
