using Base.Ui;

namespace Base.Tests;

/// <summary>The coloured card of a thing, its plate, its sign and its grid (decision 1151).</summary>
public class ColorCardTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("tick", "Counts"), ("edit", "Edit")]));

    [Fact]
    public void A_card_with_a_link_has_its_colour_its_tick_and_two_facts_and_names_are_encoded()
    {
        var html = Render(new ColorCard("<Loyalty>")
        {
            Color = "cat-3", Class = "own", Href = "/x", Off = true, SwapPart = "c-1", Figure = new Text("12"), Foot = new Text("Today"), Tail = new Text("…0042"),
            Plate = new ColorPlate("<S>", "<Store>") { Color = "cat-3" }, Keys = new TickButton("/x", true, "tick"), Note = new ColorNote(Ic.Key, new Text("Sign in"), "/y") { Beside = true },
        });
        Assert.StartsWith("<section class=\"own color-card cat-3 colc-off\"", html);
        Assert.Contains("data-swap=\"c-1\"", html);
        Assert.Contains("<a class=\"colc-name\" href=\"/x\">&lt;Loyalty&gt;</a>", html);
        Assert.Contains("class=\"colc-note colc-beside\"", html);
        Assert.Contains("<div class=\"colc-keys\">", html);
        Assert.Contains("<b class=\"colc-sum\">12</b>", html);
        Assert.Contains("<span class=\"colc-tail\">…0042</span>", html);
        Assert.DoesNotContain("<Loyalty>", html);
        Assert.DoesNotContain("<Store>", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void A_card_without_figure_or_facts_has_neither_and_a_large_one_has_a_heading()
    {
        var bare = Render(new ColorCard("Shed"));
        Assert.Contains("<h2 class=\"colc-name\">Shed</h2>", bare);
        Assert.DoesNotContain("colc-sum", bare);
        Assert.DoesNotContain("colc-foot", bare);
        var head = Render(new ColorCard("Shed") { Size = ColorCardSize.Compact, NameWraps = true, State = new ColorState(Ic.Alert, new Text("Away")), NameKey = new Text("k"), Extra = [new Text("more")] });
        Assert.StartsWith("<section class=\"color-card colc-big colc-compact\">", head);
        Assert.Contains("<h2 class=\"colc-name colc-wrap\"><span>Shed</span>k</h2>", head);
        Assert.Contains("<span class=\"colc-state\">", head);
        Assert.EndsWith("more</section>", head);
    }

    [Fact]
    public void A_small_plate_with_a_picture_keeps_the_name_for_a_screen_reader()
    {
        var html = Render(new ColorPlate("EX", "Example Store") { Small = true, Picture = "/p.png" });
        Assert.Contains("class=\"color-plate colc-small colc-pic\"", html);
        Assert.Contains("width=\"28\"", html);
        Assert.Contains("<span class=\"sr-only\">Example Store</span>", html);
        Assert.Contains("<span>EX</span>", Render(new ColorPlate("EX", "Example Store") { Picture = "/p.png" }));
    }

    [Fact]
    public void A_sign_that_may_be_changed_is_a_link_with_a_pencil()
    {
        var mark = new Avatar("Shed") { IconName = Ic.Folder };
        var link = Render(new ColorSign(mark) { Href = "/e", LabelKey = "edit", Dialog = true });
        Assert.StartsWith("<a class=\"colc-sign\" href=\"/e\" aria-label=\"Edit\"", link);
        Assert.Contains("colc-pen", link);
        var plain = Render(new ColorSign(mark));
        Assert.StartsWith("<span class=\"colc-sign\">", plain);
        Assert.DoesNotContain("colc-pen", plain);
    }

    [Theory]
    [InlineData(1, 3, 4)]
    [InlineData(4, 4, 4)]
    [InlineData(5, 5, 4)]
    [InlineData(6, 3, 4)]
    [InlineData(10, 4, 5)]
    [InlineData(8, 4, 4)]
    [InlineData(9, 3, 5)]
    [InlineData(12, 3, 6)]
    [InlineData(19, 4, 5)]
    [InlineData(24, 3, 6)]
    public void A_grid_leaves_no_card_alone_where_it_can(int n, int wide, int big)
    {
        var html = Render(new ColorCardGrid([.. Enumerable.Range(0, n).Select(i => new ColorCard("c" + i))]));
        Assert.Contains($"card-grid color-cards colc-w{wide} colc-x{big}", html);
        Assert.Equal(n <= 8, html.Contains("colc-few", StringComparison.Ordinal));
    }
}
