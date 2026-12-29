using Base.Ui;

namespace Base.Tests;

/// <summary>ListRow.State, CoverThumb and CountTile (decision 923).</summary>
public class RowCoverTests
{
    private static string Render(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), HtmlWriterTests.Texts(("unit.days", "days")));

    private static ListRow Row(RowState state) => new(null, new Text("Maths"), null) { State = state };

    [Fact]
    public void A_row_without_a_state_is_written_as_before()
    {
        const string before = "<li><div class=\"row wrap\"><div class=\"g\"><span class=\"rn\">Maths</span></div></div></li>";
        Assert.Equal(before, Render(new ListRow(null, new Text("Maths"), null)));
        Assert.Equal(before, Render(Row(RowState.None)));
    }

    [Theory]
    [InlineData(RowState.Now, "is-now")]
    [InlineData(RowState.Past, "is-past")]
    [InlineData(RowState.Off, "is-off")]
    public void A_state_adds_one_class(RowState state, string name) => Assert.Contains($"<div class=\"row wrap {name}\">", Render(Row(state)));

    [Fact]
    public void A_cover_is_decoration_unless_it_has_a_label()
    {
        var plain = Render(new CoverThumb("/a.png"));
        Assert.StartsWith("<span class=\"cover-thumb\" aria-hidden=\"true\">", plain);
        Assert.Contains("src=\"/a.png\" alt=\"\" width=\"36\" height=\"48\"", plain);
        var named = Render(new CoverThumb("/a.png") { Label = "Notebook <1>", Large = true });
        Assert.DoesNotContain("aria-hidden", named);
        Assert.Contains("class=\"cover-thumb cover-lg\"", named);
        Assert.Contains("alt=\"Notebook &lt;1&gt;\" width=\"48\" height=\"64\"", named);
        var stack = Render(new CoverThumb("/a.png", "/b.png", "/c.png") { Label = "Three" });
        Assert.StartsWith("<span class=\"cover-thumb\" role=\"img\" aria-label=\"Three\">", stack);
        Assert.Equal(3, stack.Split("alt=\"\"").Length - 1);
    }

    [Fact]
    public void A_square_cover_with_a_sign_has_the_sign_under_the_picture_and_stands_alone_without_one()
    {
        var cover = Render(new CoverThumb("/a.png") { Square = true, Sign = Ic.Music });
        Assert.StartsWith("<span class=\"cover-thumb cover-sq cover-sign\" aria-hidden=\"true\"><svg", cover);
        Assert.Contains("width=\"44\" height=\"44\"", cover);
        Assert.Contains("<b-picture></b-picture></span>", cover);
        var none = Render(CoverThumb.Without(Ic.Music, square: true));
        Assert.Contains("cover-sign", none);
        Assert.DoesNotContain("<img", none);
        var stack = Render(new CoverThumb("/a.png", "/b.png") { Sign = Ic.Music });
        Assert.DoesNotContain("cover-sign", stack);
        Assert.Equal(2, stack.Split("<b-picture>").Length - 1);
    }

    [Theory]
    [InlineData("https://example.com/a.png")]
    [InlineData("//example.com/a.png")]
    [InlineData("a.png")]
    [InlineData("/a/../b.png")]
    [InlineData("/a/%2e%2e/b.png")]
    [InlineData("/a\\b.png")]
    [InlineData("javascript:alert(1)")]
    public void A_foreign_or_odd_picture_address_is_refused(string src)
    {
        Assert.Throws<ArgumentException>(() => new CoverThumb(src));
        Assert.Throws<ArgumentException>(() => new CoverThumb("/ok.png", src));
    }

    [Fact]
    public void A_stack_holds_at_most_three() => Assert.Throws<ArgumentException>(() => new CoverThumb("/1", "/2", "/3", "/4"));

    [Fact]
    public void A_count_tile_shows_the_number_over_its_unit()
    {
        Assert.Equal("<span class=\"count-tile\"><b>17</b><span>days</span></span>", Render(new CountTile(17, "unit.days")));
        Assert.Equal("<span class=\"count-tile\"><b>1</b><span>day &lt;</span></span>", Render(CountTile.OfText(1, "day <")));
    }
}
