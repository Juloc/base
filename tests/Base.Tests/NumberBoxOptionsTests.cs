using Base.Ui;

namespace Base.Tests;

/// <summary>The opt-in options of the number tiles: ShowIcon, Spark and SparkLabel on NumberBox, Raised on NumberStrip. Without them the markup is what it was.</summary>
public class NumberBoxOptionsTests
{
    private static string R(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(("t.name", "Name <&>"), ("t.list", "Clients")));

    [Fact]
    public void WithoutTheOptionsTheMarkupIsUnchanged()
    {
        Assert.Equal("<div><b>7</b><span>Name &lt;&amp;&gt;</span></div>", R(new NumberBox("clock", 7, "t.name")));
        Assert.Equal("<a href=\"/x\"><b>1 GB</b><span>Name &lt;&amp;&gt;</span><span class=\"number-sub\">of 2</span></a>", R(new NumberBox("clock", "1 GB", "t.name", "/x") { Sub = "of 2" }));
        Assert.Equal("<div class=\"selected\"><span class=\"number-tag\"><span class=\"badge\">Done</span></span><b>5</b><span>Name &lt;&amp;&gt;</span></div>".Replace("<span class=\"badge\">Done</span>", R(new StateTag("ok") { Text = "Done" })), R(new NumberBox("clock", 5, "t.name") { Selected = true, Badge = new StateTag("ok") { Text = "Done" } }));
        var strip = R(new NumberStrip("t.list", new NumberBox("clock", 1, "t.name"), new NumberBox("clock", 2, "t.name"), new NumberBox("clock", 3, "t.name"), new NumberBox("clock", 4, "t.name"), new NumberBox("clock", 5, "t.name")) { Many = true });
        Assert.StartsWith("<div class=\"trio many\" role=\"group\"", strip);
        Assert.DoesNotContain("raised", strip);
    }

    [Fact]
    public void ShowIconPutsTheIconAndTheTagInTheFirstRow()
    {
        var html = R(new NumberBox("clock", 7, "t.name") { ShowIcon = true, Badge = new StateTag("ok") { Text = "VPN" } });
        Assert.Contains("class=\"has-icon\"", html);
        var top = html.IndexOf("number-top", StringComparison.Ordinal);
        Assert.True(top > 0 && top < html.IndexOf("class=\"dot\"", StringComparison.Ordinal) && html.IndexOf("class=\"dot\"", StringComparison.Ordinal) < html.IndexOf("number-tag", StringComparison.Ordinal) && html.IndexOf("number-tag", StringComparison.Ordinal) < html.IndexOf("<b>", StringComparison.Ordinal));
        Assert.Contains("number-name", html);
        Assert.DoesNotContain("class=\"dot\"", R(new NumberBox("clock", 7, "t.name")));
    }

    [Fact]
    public void SparkIsDrawnOnlyWithValuesAndEncodesItsLabel()
    {
        Assert.DoesNotContain("number-spark", R(new NumberBox("clock", 1, "t.name")));
        Assert.DoesNotContain("number-spark", R(new NumberBox("clock", 1, "t.name") { Spark = [] }));
        var html = R(new NumberBox("clock", 1, "t.name") { Sub = "s", Spark = [1, 3, 2], SparkLabel = "Speed <x>" });
        Assert.Contains("number-spark", html); Assert.Contains("class=\"spark f-b\"", html); Assert.Contains("Speed &lt;x&gt;", html);
        Assert.True(html.IndexOf("number-sub", StringComparison.Ordinal) < html.IndexOf("number-spark", StringComparison.Ordinal));
    }

    [Fact]
    public void RaisedNeedsManyAndSelectedSaysCurrentOnALink()
    {
        NumberBox[] boxes = [new("clock", 1, "t.name", "/a") { Selected = true }, new("clock", 2, "t.name")];
        Assert.Contains("trio many raised", R(new NumberStrip("t.list", boxes) { Many = true, Raised = true }));
        Assert.DoesNotContain("raised", R(new NumberStrip("t.list", boxes) { Raised = true }));
        Assert.Contains("aria-current=\"true\"", R(new NumberStrip("t.list", boxes) { Many = true, Raised = true }));
    }
}
