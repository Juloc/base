using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The looks of a chart (ChartLook) and the colour of a selector chip.</summary>
public class ChartVariantTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static ChartPoint[] Points() => Enumerable.Range(0, 5).Select(i => new ChartPoint("P" + i, [10 + i, 5])).ToArray();

    [Theory]
    [InlineData(ChartLook.Set, null)]
    [InlineData(ChartLook.Raised, "ch-look-raised")]
    [InlineData(ChartLook.Soft, "ch-look-soft")]
    public void The_look_is_a_class_of_the_figure_for_every_kind(ChartLook look, string? cls)
    {
        foreach (var kind in Enum.GetValues<ChartKind>())
        {
            var html = Render(new Chart("c", [new("A"), new("B")], Points()) { Kind = kind, Look = look });
            var figure = html[..html.IndexOf('>', html.IndexOf("<figure"))];
            if (cls is null) { Assert.DoesNotContain("ch-look", figure); Assert.DoesNotContain("<lineargradient", html, StringComparison.OrdinalIgnoreCase); }
            else Assert.Contains(cls, figure);
        }
    }

    [Fact]
    public void A_look_other_than_set_gives_every_series_a_gradient_that_its_marks_use()
    {
        var html = Render(new Chart("c", [new("A"), new("B")], Points()) { Kind = ChartKind.Bars, Look = ChartLook.Soft });
        Assert.Contains("id=\"c-g0\"", html);
        Assert.Contains("fill=\"url(#c-g1)\"", html);
        Assert.Contains(" rx=\"", html);
    }
}
