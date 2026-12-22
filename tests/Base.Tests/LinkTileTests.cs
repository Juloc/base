using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The parts of decision 939: tiles that are one link, a widget's linked tile and rows, the buttons of a form and of a row.</summary>
public class LinkTileTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(("t.head", "Sites"), ("t.save", "Save")));

    private const string Blank = " target=\"_blank\" rel=\"noopener noreferrer\"";

    /// <summary>No link begins before the one before it is closed.</summary>
    private static void NoNestedLinks(string html)
    {
        var depth = 0;
        foreach (Match m in Regex.Matches(html, "<a[ >]|</a>"))
        {
            depth += m.Value == "</a>" ? -1 : 1;
            Assert.InRange(depth, 0, 1);
        }
    }

    private static int Count(string html, string what) => Regex.Matches(html, what).Count;

    [Fact]
    public void A_tile_has_one_heading_with_the_link_and_the_address_beside_it()
    {
        var html = Render(new LinkTile("/sites/1", "blog")
        {
            Lead = new Lead(Ic.Globe, "c"), Badge = Badge.OfText("Online", BadgeKind.Ok),
            Address = "blog.example.com", AddressHref = "https://blog.example.com/",
            Content = [new Text("content")], Foot = new Text("foot"),
        });
        Assert.StartsWith("<section class=\"card pad stack dd\"><div class=\"cluster between\"><span class=\"dot c\">", html);
        Assert.Contains("<h2 class=\"tile-title\"><a class=\"media-link\" href=\"/sites/1\">blog</a></h2>", html);
        Assert.Contains("<div class=\"dd\"><a class=\"rn mono\" href=\"https://blog.example.com/\"" + Blank + ">blog.example.com</a></div>", html);
        Assert.EndsWith("content<span class=\"rm\">foot</span></section>", html);
        Assert.Equal(1, Count(html, "<h[1-6]"));
        NoNestedLinks(html);
    }

    [Fact]
    public void An_address_without_a_link_is_quiet_text_and_what_is_left_out_is_not_written()
    {
        Assert.Contains("<div><span class=\"rn mono muted\">blog.example.com</span></div>", Render(new LinkTile("/s", "blog") { Address = "blog.example.com" }));
        Assert.Equal("<section class=\"card pad stack dd\"><h2 class=\"tile-title\"><a class=\"media-link\" href=\"/s\">blog</a></h2></section>", Render(new LinkTile("/s", "blog")));
    }

    [Fact]
    public void Names_and_addresses_are_encoded()
    {
        var tile = Render(new LinkTile("/s?a=1&b=\"2", "<b>") { Address = "<i>", AddressHref = "/x" });
        var rows = Render(new WidgetRows("/", new Text("<u>"), new WidgetRow("/s", "<s>")));
        foreach (var raw in new[] { "<b>", "<i>", "\"2" }) Assert.DoesNotContain(raw, tile);
        Assert.Contains("&lt;b&gt;", tile);
        Assert.DoesNotContain("<u>", rows);
        Assert.DoesNotContain("<s>", rows);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("//example.com/x")]
    [InlineData("data:text/html,x")]
    public void An_address_base_refuses_is_refused_in_every_link(string href)
    {
        Assert.Throws<ArgumentException>(() => Render(new LinkTile(href, "a")));
        Assert.Throws<ArgumentException>(() => Render(new LinkTile("/", "a") { Address = "a", AddressHref = href }));
        Assert.Throws<ArgumentException>(() => Render(new WidgetLink(href)));
        Assert.Throws<ArgumentException>(() => Render(new WidgetRows(href, new Text("h"))));
        Assert.Throws<ArgumentException>(() => Render(new WidgetRows("/", new Text("h"), new WidgetRow(href, "a"))));
    }

    [Fact]
    public void A_grid_holds_its_tiles_and_takes_its_columns_from_the_stylesheet()
    {
        Assert.Equal("<div class=\"tile-grid\">ab</div>", Render(new TileGrid(new Text("a"), new Text("b"))));
        var css = Repo.Read("src", "Base.Ui", "Components", "LinkTile", "LinkTile.css");
        Assert.Contains("repeat(auto-fill, minmax(min(100%, 14rem), 1fr))", css);
    }

    [Fact]
    public void A_widget_tile_is_one_link_in_a_new_tab_with_something_beside_it()
    {
        Assert.Equal("<a class=\"wg-link\" href=\"/learn\"" + Blank + ">12</a>", Render(new WidgetLink("/learn", new Text("12"))));
        Assert.Equal("<a class=\"wg-link\" href=\"/learn\"" + Blank + "><div class=\"row\"><div class=\"g\">12</div>ring</div></a>", Render(new WidgetLink("/learn", new Text("12")) { Aside = new Text("ring") }));
    }

    [Fact]
    public void Widget_rows_are_links_of_their_own_beside_the_link_of_the_head()
    {
        var html = Render(new WidgetRows("/", new T("t.head"), new WidgetRow("/sites/1", "blog", new Text("ok"))));
        Assert.Equal("<div class=\"wg-link\"><a class=\"media-link rm\" href=\"/\"" + Blank + ">Sites</a><a class=\"line dd media-link\" href=\"/sites/1\"" + Blank + "><span class=\"g rn\">blog</span>ok</a></div>", html);
        NoNestedLinks(html);
        var many = Enumerable.Range(0, WidgetRows.MaxRows + 1).Select(i => new WidgetRow("/", "n")).ToArray();
        Assert.Throws<ArgumentException>(() => Render(new WidgetRows("/", new Text("h"), many)));
    }

    [Fact]
    public void Form_buttons_stand_in_their_box()
    {
        Assert.Equal("<div class=\"form-actions\">ab</div>", Render(new FormActions(new Text("a"), new Text("b"))));
    }

    [Fact]
    public void A_row_wraps_its_end_only_when_it_says_the_end_holds_buttons()
    {
        Assert.Equal("<li><div class=\"row wrap\"><div class=\"g\"><span class=\"rn\">a</span></div>b</div></li>", Render(new ListRow(null, new Text("a"), null, new Text("b"))));
        Assert.Equal("<li><div class=\"row wrap\"><div class=\"g\"><span class=\"rn\">a</span></div><span class=\"row-end\">b</span></div></li>", Render(new ListRow(null, new Text("a"), null, new Text("b")) { EndButtons = true }));
        Assert.DoesNotContain("row-end", Render(new ListRow(null, new Text("a"), null) { EndButtons = true }));
        Assert.Throws<InvalidOperationException>(() => Render(new ListRow(null, new Text("a"), null, new Text("b")) { EndButtons = true, Href = "/x" }));
    }
}
