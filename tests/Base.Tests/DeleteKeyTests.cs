using Base.Ui;

namespace Base.Tests;

/// <summary>The delete key (decision 1015): from 900 px a red key of its own, last; below that the last line of the "⋮". One per page; an action marked InMenu and further destructive ones stay in the menu.</summary>
public class DeleteKeyTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts([("t.save", "Save"), ("t.share", "Share"), ("t.del", "Delete"), ("t.purge", "Purge"), ("t.old", "Forget"), ("bar.more", "More"), ("bar.actions", "Actions"), ("bar.clear", "Clear"), ("bar.selected", "selected")]);

    private static LinkButton Save => new("/s", "t.save", ButtonKind.Primary) { IconName = Ic.Check };
    private static LinkButton Delete => new("/d", "t.del", ButtonKind.QuietDanger) { IconName = Ic.Trash };

    private static string Render(string place, params IComponent[] actions)
    {
        var p = PageActions.Of([new ActionBar(null, null, actions) { Pill = true, SelectionForm = "rows", SelectionActions = actions }])!;
        return HtmlWriterTests.Render((ref Html h) =>
        {
            if (place == "top") p.WriteButtons(ref h, "m", "top-acts");
            else if (place == "dock") p.WriteButtons(ref h, "m", "dock-acts", dock: true);
            else if (place == "lines") { p.WriteRest(ref h); p.WriteDelete(ref h); }
            else p.WriteSelection(ref h, "s");
        }, Texts);
    }

    [Theory]
    [InlineData("top")]
    [InlineData("dock")]
    [InlineData("selection")]
    public void The_key_stands_last_after_the_menu(string place)
    {
        var html = Render(place, Delete, Save, new LinkButton("/x", "t.share") { IconName = Ic.Share });
        var key = html.IndexOf("bar-del", StringComparison.Ordinal);
        Assert.True(key > html.LastIndexOf("class=\"menu act-menu\"", StringComparison.Ordinal), html);
        Assert.True(key > html.IndexOf("Share", StringComparison.Ordinal), html);
        Assert.Contains("class=\"act-label\">Delete<", html[key..]);
    }

    [Theory]
    [InlineData("top")]
    [InlineData("lines")]
    [InlineData("selection")]
    public void On_a_phone_it_is_the_last_line_of_the_menu(string place)
    {
        var html = Render(place, Delete, Save, new LinkButton("/x", "t.share") { IconName = Ic.Share });
        var line = html.IndexOf("<div class=\"del-line\">", StringComparison.Ordinal);
        Assert.True(line >= 0 && line > html.LastIndexOf("Share", StringComparison.Ordinal), html);
    }

    [Theory]
    [InlineData("top")]
    [InlineData("dock")]
    [InlineData("selection")]
    public void A_page_with_one_action_beside_delete_is_written(string place) => Assert.Contains("bar-del", Render(place, Save, Delete));

    [Fact]
    public void Only_one_delete_key_and_InMenu_stays_in_the_menu()
    {
        var html = Render("top", Save, new LinkButton("/p", "t.purge", ButtonKind.Danger) { IconName = Ic.Trash, InMenu = true }, Delete, new LinkButton("/o", "t.old", ButtonKind.Danger) { IconName = Ic.Trash });
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "bar-del\\b(?!-)"));
        var key = html.IndexOf("bar-del", StringComparison.Ordinal);
        Assert.Contains("Delete", html[key..]);
        Assert.True(html.IndexOf("Purge", StringComparison.Ordinal) < key && html.IndexOf("Forget", StringComparison.Ordinal) < key, html);
    }
}
