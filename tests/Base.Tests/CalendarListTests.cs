using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The markup of the list of calendars (decision 910).</summary>
public class CalendarListTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("callist.label", "Calendars"), ("callist.add", "Add"), ("callist.settings", "Settings"), ("callist.settings_of", "Settings of {name}"), ("own", "From this app")));

    private static CalendarRow Row(string key, bool on, CalendarColour colour) => new(key, "<Work>", on, colour) { Action = "/show", Fields = [("id", key)] };

    [Fact]
    public void A_row_is_a_form_that_asks_for_the_other_state_and_swaps_itself_and_the_named_parts()
    {
        var html = Render(new CalendarList("side", new CalendarGroup("a@example.com", [Row("a1", true, CalendarColour.Category(3))])) { SwapParts = ["week"], AddHref = "/add" });
        Assert.Contains("data-swap=\"side-a1\"", html);
        Assert.Contains("<b-swap data-parts=\"side-a1 week\">", html);
        Assert.Contains("action=\"/show\"", html);
        Assert.Contains("name=\"on\" value=\"false\"", html);
        Assert.Contains("<button class=\"cl-row on cat-3\" type=\"submit\" aria-pressed=\"true\" data-swap-focus=\"side-a1\">", html);
        Assert.Contains("&lt;Work&gt;", html);                                   // a name of data is text
        Assert.Contains("<details class=\"cl-g\" open>", html);
        Assert.Contains("class=\"cl-add\" href=\"/add\"", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void A_free_colour_is_an_svg_box_with_attributes_and_an_unticked_one_has_no_fill()
    {
        var html = Render(new CalendarList("s", new CalendarGroup("", [Row("on", true, CalendarColour.Free("#F6BF26")), Row("off", false, CalendarColour.Free("#3f51b5"))]) { NameKey = "own", Open = false }));
        Assert.Contains("From this app", html);
        Assert.Contains("fill=\"#f6bf26\" stroke=\"#f6bf26\"", html);
        Assert.Contains("fill=\"none\" stroke=\"#3f51b5\"", html);
        Assert.Single(Regex.Matches(html, "<path d="));                           // the tick of the one that is on
        Assert.Contains("stroke=\"#14202c\"", html);                              // dark on a light colour
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("<details class=\"cl-g\" open>", html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("red")]
    [InlineData("#fff")]
    [InlineData("#12345g")]
    [InlineData("#123456\" onload=\"x")]
    public void Only_a_hex_colour_of_six_digits_is_a_free_colour(string? value)
    {
        var colour = CalendarColour.Free(value, fallback: 4);
        Assert.Null(colour.Hex);
        Assert.Equal(4, colour.Index);
    }

    [Theory]
    [InlineData("#000000", "#ffffff")]
    [InlineData("#3f51b5", "#ffffff")]
    [InlineData("#f6bf26", "#14202c")]
    [InlineData("#ffffff", "#14202c")]
    public void The_tick_reads_on_its_box(string hex, string ink) => Assert.Equal(ink, CalendarColour.Ink(hex));

    [Fact]
    public void A_row_can_be_a_link_and_carry_a_mark_and_settings_and_a_group_too()
    {
        var row = new CalendarRow("r", "Old", false, CalendarColour.Category(0)) { Href = "/toggle", Mark = "no longer read", SettingsHref = "/r" };
        var html = Render(new CalendarList("s", new CalendarGroup("acc", [row]) { Mark = "no longer read", SettingsHref = "/g" }));
        Assert.Contains("href=\"/toggle\" role=\"checkbox\" aria-checked=\"false\"", html);
        Assert.DoesNotContain("<form", html);
        Assert.Equal(2, Regex.Matches(html, "class=\"cl-mark\" title=\"no longer read\"").Count);
        Assert.Contains("href=\"/r\" aria-label=\"Settings of Old\"", html);
        Assert.Contains("href=\"/g\" aria-label=\"Settings of acc\"", html);
        Assert.True(html.IndexOf("href=\"/g\"", StringComparison.Ordinal) > html.IndexOf("</details>", StringComparison.Ordinal));   // not a link inside the summary
    }

    [Fact]
    public void A_row_takes_exactly_one_way_and_a_name()
    {
        Assert.Throws<ArgumentException>(() => Render(new CalendarList("s", new CalendarGroup("a", [new CalendarRow("r", "n", true, default)]))));
        Assert.Throws<ArgumentException>(() => Render(new CalendarList("s", new CalendarGroup("a", [Row("Not A Name", true, default)]))));
    }

    [Fact]
    public void A_row_with_settings_has_a_menu_at_the_pointer_and_one_without_has_none()
    {
        var row = Row("a1", true, CalendarColour.Category(3)) with { SettingsHref = "/s/a1" };
        var html = Render(new CalendarList("s", new CalendarGroup("g@example.com", [row, Row("a2", true, CalendarColour.Category(1))]) { SettingsHref = "/g" }));
        Assert.Equal(2, Regex.Matches(html, "<b-context class=\"cl-ctx\" data-context=\"app\">").Count);       // the group and the row with settings
        Assert.Equal(2, Regex.Matches(html, "<b-menu>").Count);
        Assert.Contains("class=\"cl-l\" data-no-context", html);
        var own = Render(new CalendarList("s", new CalendarGroup("g", [Row("a1", true, CalendarColour.Category(3)) with { Menu = [MenuItem.Link("callist.settings", "/only")] }])));
        Assert.Contains("href=\"/only\"", own);
        Assert.DoesNotContain("b-context", Render(new CalendarList("s", new CalendarGroup("g", [Row("a1", true, CalendarColour.Category(3))]))));
    }
}
