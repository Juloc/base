using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>StatTile and StatTiles: encoded text, one link named by its name, aria-current only on a link, no graph without values, one item per tile.</summary>
public class StatTileTests
{
    private static string R(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(("t.name", "Name <&>"), ("t.list", "Clients")));

    [Fact]
    public void TextIsEncoded()
    {
        var html = R(new StatTile("clock", "1 <b>") { LabelText = "<i>Client</i>", Sub = "<u>2</u>", SparkLabel = "x", Spark = [1, 2] });
        Assert.Contains("1 &lt;b&gt;", html); Assert.Contains("&lt;i&gt;Client&lt;/i&gt;", html); Assert.Contains("&lt;u&gt;2&lt;/u&gt;", html);
        Assert.DoesNotContain("<i>", html); Assert.DoesNotContain("<u>", html);
    }

    [Fact]
    public void HrefMakesOneLinkNamedByItsName()
    {
        var html = R(new StatTile("clock", "1") { LabelText = "Client", Href = "/c" });
        Assert.Equal(1, html.Split("<a ").Length - 1);
        var id = Regex.Match(html, "aria-labelledby=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(id);
        Assert.Contains("id=\"" + id + "\"", html);
        Assert.DoesNotContain("<a ", R(new StatTile("clock", "1") { LabelKey = "t.name" }));
    }

    [Fact]
    public void SelectedSaysCurrentOnlyOnALink()
    {
        var link = R(new StatTile("clock", "1") { LabelKey = "t.name", Href = "/c", Selected = true });
        var plain = R(new StatTile("clock", "1") { LabelKey = "t.name", Selected = true });
        Assert.Contains("aria-current=\"true\"", link); Assert.Contains("selected", link);
        Assert.Contains("selected", plain); Assert.DoesNotContain("aria-current", plain);
        Assert.DoesNotContain("aria-current", R(new StatTile("clock", "1") { LabelKey = "t.name", Href = "/c" }));
    }

    [Fact]
    public void NoSparkMarkupWithoutValues()
    {
        Assert.DoesNotContain("st-spark", R(new StatTile("clock", "1") { LabelKey = "t.name" })); Assert.DoesNotContain("class=\"spark\"", R(new StatTile("clock", "1") { LabelKey = "t.name" }));
        Assert.DoesNotContain("st-spark", R(new StatTile("clock", "1") { LabelKey = "t.name", Spark = [] })); Assert.DoesNotContain("class=\"spark\"", R(new StatTile("clock", "1") { LabelKey = "t.name", Spark = [] }));
        Assert.Contains("st-spark", R(new StatTile("clock", "1") { LabelKey = "t.name", Spark = [1, 3] })); Assert.Contains("class=\"spark\"", R(new StatTile("clock", "1") { LabelKey = "t.name", Spark = [1, 3] }));
    }

    [Fact]
    public void TheGridWritesOneItemPerTile()
    {
        var html = R(new StatTiles("t.list", new StatTile("clock", "1") { LabelText = "A" }, new StatTile("clock", "2") { LabelText = "B", Href = "/b" }, new StatTile("clock", "3") { LabelText = "C" }));
        Assert.Equal(3, html.Split("<li>").Length - 1);
        Assert.Contains("<ul class=\"stat-tiles\"", html); Assert.Contains("aria-label=\"Clients\"", html);
    }
}
