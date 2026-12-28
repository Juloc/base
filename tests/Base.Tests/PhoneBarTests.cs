using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>One list of actions for every width (decision 1091): the "⋮" of a phone has every action but the main one, in the order and with the words of the pill; the bar shows as many of them as keys as its width holds (decision 1101).</summary>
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
    public void The_group_of_the_page_holds_the_main_action_only_the_other_keys_are_written_apart()
    {
        var bar = HtmlWriterTests.Render((ref Html h) => Page().WriteButtons(ref h, "m", "top-acts", round: true), Texts);
        Assert.Single(Regex.Matches(bar, "top-main"));
        Assert.Matches("class=\"[^\"]*top-wide[^\"]*\"[^>]*aria-label=\"Head\"|aria-label=\"Head\"[^>]*class=\"[^\"]*top-wide", bar);      // the head's key: the stylesheet shows it from 900 px
        Assert.DoesNotContain("top-x", bar);
        Assert.Contains(".shell-head .top-acts > .top-wide.top-wide { display: none; }", Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
    }

    [Fact]
    public void No_step_of_the_old_fitting_is_left()
    {
        Assert.DoesNotMatch(@"\.(kw|ks|tl)-\d|fit-twin", Repo.AllCss());
    }

    [Fact]
    public void Only_an_action_with_an_icon_that_is_not_red_and_not_kept_in_the_menu_may_be_a_key()
    {
        var p = PageActions.Of([new ActionBar(null, null, new LinkButton("/main", "t.main", ButtonKind.Primary) { IconName = "check" }, Key("t.a"),
            new LinkButton("/c", "t.head"), Key("t.b", ButtonKind.QuietDanger), new LinkButton("/rare", "t.rare") { IconName = "check", InMenu = true }, Key("t.del", ButtonKind.Danger))])!;
        Assert.Equal(["t.a"], p.PhoneCandidates().Cast<LinkButton>().Select(b => b.LabelKey));
        Assert.True(p.HasFixedLines(1));
    }

    // TopKeys.css is written out place by place: each step's width is the name's room plus its places of 44 px (the longest names: 40 % of the bar), and it shows the key before the "⋮" and the last key without one
    [Fact]
    public void The_steps_of_the_stylesheet_hold_the_name_and_the_places()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopKeys.css");
        var steps = Regex.Matches(css, @"@container bar \(min-width: (\d+)px\) \{ \.shell-head\.kt-([abc]) > \.top-keys > \.top-key\.at-(\d+)\.at-\d+, [^,{]*\.top-key\.at-(\d+)\.end ");
        Assert.Equal(3 * 16, steps.Count);
        foreach (Match m in steps)
        {
            var (width, room, last) = (int.Parse(m.Groups[1].Value), m.Groups[2].Value, int.Parse(m.Groups[4].Value));
            Assert.Equal(last - 1, int.Parse(m.Groups[3].Value));
            Assert.Equal(room switch { "a" => 92 + 44 * last, "b" => 144 + 44 * last, _ => (int)Math.Ceiling(44 * last / 0.6) }, width);
        }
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
