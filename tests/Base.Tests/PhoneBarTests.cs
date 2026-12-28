using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>One list of actions for every width (decision 1091): a phone's bar has the main action, and the "⋮" every other one in the order and with the words of the pill. Nothing is chosen by the width or by the length of the page's name.</summary>
public partial class PhoneBarTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts([("t.main", "Main"), ("t.head", "Head"), ("t.a", "Alpha"), ("t.b", "Beta"), ("t.rare", "Rare"), ("t.del", "Delete"), ("bar.more", "More"), ("bar.actions", "Actions")]);

    [GeneratedRegex(">(Main|Head|Alpha|Beta|Rare|Delete)<")]
    private static partial Regex Words();

    private static LinkButton Key(string key, ButtonKind kind = ButtonKind.Quiet) => new("/" + key, key, kind) { IconName = "check" };

    private static PageActions Page() => PageActions.Of([
        new ActionBar(null, null, Key("t.head")) { FirstIsHeadKey = true },
        new ActionBar(null, null, new LinkButton("/rare", "t.rare") { IconName = "check", InMenu = true }, Key("t.main", ButtonKind.Primary), Key("t.a"), Key("t.del", ButtonKind.Danger), Key("t.b"))])!;

    private static List<string> Said(string html) => [.. Words().Matches(html).Select(m => m.Groups[1].Value)];

    [Fact]
    public void The_pill_and_the_phone_say_the_same_in_the_same_order()
    {
        var p = Page();
        var pill = HtmlWriterTests.Render((ref Html h) => p.WriteButtons(ref h, "d", "dock-acts", dock: true), Texts);
        var lines = HtmlWriterTests.Render((ref Html h) => { p.WriteRest(ref h); p.WriteDelete(ref h); }, Texts);
        Assert.Equal(["Head", "Alpha", "Beta", "Rare", "Delete"], Said(lines));
        // the pill: the main key, the keys in the same order, then its "⋮" (Rare) and the delete key
        Assert.Equal(["Main", "Head", "Alpha", "Beta", "Rare", "Delete"], Said(pill));
    }

    [Fact]
    public void A_phone_bar_holds_the_main_action_only()
    {
        var bar = HtmlWriterTests.Render((ref Html h) => Page().WriteButtons(ref h, "m", "top-acts", round: true), Texts);
        Assert.Single(Regex.Matches(bar, "top-main"));
        Assert.Matches("class=\"[^\"]*top-wide[^\"]*\"[^>]*aria-label=\"Head\"|aria-label=\"Head\"[^>]*class=\"[^\"]*top-wide", bar);      // the head's key: the stylesheet shows it from 900 px
        Assert.DoesNotContain("top-x", bar);
        Assert.Contains(".shell-head .top-acts > .top-wide.top-wide { display: none; }", Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
    }

    [Fact]
    public void Nothing_depends_on_the_width_of_the_window_or_the_length_of_the_name()
    {
        Assert.DoesNotMatch(@"\.(kw|ks|tl)-\d|fit-twin", Repo.AllCss());
    }

    // a Toolbar's search stands in a row in a form, and the phone's rules hide both (ItemBar.css): a page that keeps its search has to show each of them
    [Fact]
    public void A_search_that_stays_in_the_page_shows_the_toolbar_around_it()
    {
        var hidden = Repo.Read("src", "Base.Ui", "Components", "ItemBar", "ItemBar.css");
        var stays = Repo.Read("src", "Base.Ui", "Components", "PageOptions", "PageOptions.css");
        foreach (var box in new[] { ".list-bar", ".list-bar-row" })
        {
            Assert.Contains($"  {box}:not(:has(", hidden);
            Assert.Contains($".page.search-stays {box}:has(.list-bar-search) {{ display:", stays);
        }
    }
}
