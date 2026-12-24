using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>A spark that names its times (decision 973): without moments it is written as it was, with them the times stand under it, a table holds every value and the script is linked.</summary>
public class SparkMomentsTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static (string Html, IReadOnlyList<string> Files) Render(IComponent c, PartForms? app = null)
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, uses) { Forms = app ?? PartForms.Default };
        c.Write(ref h);
        return (Encoding.UTF8.GetString(buffer.WrittenSpan), uses.Files);
    }

    private static SparkMoment[] Moments(int n) => [.. Enumerable.Range(0, n).Select(i => new SparkMoment($"{i:00}:00", $"{i} requests", $"{i:00}:00 to {i + 1:00}:00"))];

    [Fact]
    public void Without_moments_nothing_is_written_that_was_not_there()
    {
        var (html, files) = Render(new Spark([1, 2, 3]) { Form = PartForm.A });
        Assert.Equal("<svg class=\"spark\" viewbox=\"0 0 100 32\" preserveaspectratio=\"none\" aria-hidden=\"true\"><path class=\"sp-area\" d=\"M0 21.33 L50 12.67 L100 4 L100 32 L0 32 Z\"></path><path class=\"sp-line\" d=\"M0 21.33 L50 12.67 L100 4\"></path><path class=\"sp-halo\" d=\"M100 4h0\"></path><path class=\"sp-dot\" d=\"M100 4h0\"></path></svg>", html);
        Assert.Equal(["c/Spark.css"], files);
        Assert.DoesNotContain("b-spark", Render(new Spark([1, 2, 3]), new PartForms(Spark: PartForm.B)).Html);
    }

    [Theory]
    [InlineData(PartForm.A)]
    [InlineData(PartForm.B)]
    public void With_moments_the_first_middle_and_last_time_stand_under_it_and_the_table_holds_all(PartForm form)
    {
        var (html, files) = Render(new Spark([3, 1, 4, 1, 5]) { Moments = Moments(5), Form = form, Label = "Requests" });
        Assert.StartsWith("<b-spark class=\"spark-wrap\" role=\"group\" aria-label=\"Requests\">", html);
        Assert.Contains("<span class=\"spark-x\" aria-hidden=\"true\"><span>00:00</span><span>02:00</span><span>04:00</span></span>", html);
        Assert.Equal(5, html.Split("<tr>").Length - 1);
        Assert.Contains("<th scope=\"row\">01:00 to 02:00</th><td>1 requests</td>", html);
        Assert.Equal(["c/Spark.css", "c/Spark.js"], files);
    }

    [Fact]
    public void A_value_that_is_no_number_leaves_its_moment_out_and_the_counts_must_match()
    {
        var (html, _) = Render(new Spark([1, double.NaN, 2]) { Moments = Moments(3) });
        Assert.Equal(2, html.Split("<tr>").Length - 1);
        Assert.DoesNotContain("1 requests", html);
        Assert.Contains("aria-label=\"Values over time\"", html);
        Assert.Throws<ArgumentException>(() => Render(new Spark([1, 2]) { Moments = Moments(3) }));
        Assert.Contains("<div class=\"spark-empty\">", Render(new Spark([]) { Moments = [] }).Html);
    }

    [Fact]
    public void Words_of_the_caller_are_encoded()
    {
        var (html, _) = Render(new Spark([1]) { Moments = [new SparkMoment("<a>", "\"x\"")] });
        Assert.DoesNotContain("<a>", html);
        Assert.Contains("&lt;a&gt;", html);
    }

    [Fact]
    public void In_a_linked_number_box_the_table_is_hidden_from_a_screen_reader()
    {
        var linked = Render(new NumberBox("clock", 1, "chart.total", "/x") { Spark = [1, 2], SparkMoments = Moments(2) }).Html;
        Assert.Contains("<table class=\"sr-only spark-data\" aria-hidden=\"true\">", linked);
        Assert.DoesNotContain("aria-hidden=\"true\"><tbody", Render(new NumberBox("clock", 1, "chart.total") { Spark = [1, 2], SparkMoments = Moments(2) }).Html);
    }

    [Fact]
    public void A_top_of_the_scale_makes_a_share_as_high_as_it_is()
    {
        Assert.Contains("<i class=\"sp-v-100\"></i><i class=\"sp-v-100\"></i>", Render(new Spark([67, 67]) { Form = PartForm.B }).Html);
        Assert.Contains("<i class=\"sp-v-67\"></i><i class=\"sp-v-67\"></i>", Render(new Spark([67, 67]) { Form = PartForm.B, Max = 100 }).Html);
        Assert.Contains("<i class=\"sp-v-50\"></i><i class=\"sp-v-100\"></i>", Render(new Spark([100, 200]) { Form = PartForm.B, Max = 100 }).Html);
        Assert.Contains("d=\"M0 17 L100 17\"", Render(new Spark([50, 50]) { Form = PartForm.A, Max = 100 }).Html);
        Assert.Contains("sp-v-42", Render(new NumberBox("cpu", 1, "chart.total") { Spark = [42, 42], SparkForm = PartForm.B, SparkMax = 100 }).Html);
    }
}
