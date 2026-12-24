using Base.Ui;
using Xunit;

namespace Base.Tests;

/// <summary>The phone bar's room (decision 877): the page's name and the keys half and half, what one side does not need the other takes; by the width alone.</summary>
public class BarFitTests
{
    // the bell and the picture stay; the "⋮" and the main action are places 3 and 4
    private static int Keys(BarFit fit, int screen)
    {
        var n = 0;
        while (fit.Width(n + 1) <= screen) n++;
        return n;
    }

    [Theory]
    [InlineData("Liste", 320, 5)]          // a short name leaves the rest to the keys
    [InlineData("Liste", 375, 6)]
    [InlineData("Liste", 430, 7)]
    [InlineData("Merkliste", 320, 4)]
    [InlineData("Merkliste", 375, 5)]
    [InlineData("Merkliste", 430, 6)]
    [InlineData("Ein sehr langer Seitenname mit vielen Wörtern", 320, 3)]          // a long name keeps half: the keys get the other half
    [InlineData("Ein sehr langer Seitenname mit vielen Wörtern", 375, 3)]
    [InlineData("Ein sehr langer Seitenname mit vielen Wörtern", 430, 4)]
    public void The_keys_get_half_of_the_bar_or_all_the_name_leaves(string name, int screen, int keys) => Assert.Equal(keys, Keys(new BarFit(2, name, back: false), screen));

    [Theory]
    [InlineData("Things to remember", false)]
    [InlineData("Ein sehr langer Seitenname mit vielen Wörtern", false)]
    [InlineData("Ein sehr langer Seitenname mit vielen Wörtern", true)]
    public void The_main_action_stands_on_a_phone_of_375_px_whatever_the_name(string name, bool back)
    {
        var fit = new BarFit(2, name, back);
        Assert.True(BarFit.Step(fit.MainWidth) <= 375);
        Assert.Contains("." + fit.Main() + ",", Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
    }

    [Fact]
    public void A_short_name_keeps_the_main_action_as_early_as_its_place_does()
    {
        var fit = new BarFit(2, "Liste", back: false);
        Assert.Equal(fit.Key(1), fit.Main());
    }

    [Fact]
    public void A_class_names_the_width_from_which_a_key_stands_in_the_bar_rounded_to_a_step_of_the_stylesheet()
    {
        var fit = new BarFit(2, "Merkliste", back: false);
        Assert.Equal("kw-" + BarFit.Step(fit.Width(4)), fit.Key(1));                 // bell, picture, "⋮", main
        Assert.True(BarFit.Step(fit.Width(5)) > BarFit.Step(fit.Width(4)));
        var css = Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css");
        for (var place = 1; place <= 8; place++) Assert.Contains("." + fit.Key(place) + ",", css);
        Assert.Equal(896, BarFit.Step(5000));
        for (var step = 264; step <= 896; step += step < 448 ? 8 : 32) Assert.Contains($".kw-{step},:is(.with-search, :has(.list-bar-search)) .ks-{step}{{--k:none;--m:flex}}", css);
        Assert.Contains("body:not(:has(.list-bar-search)) .shell:not(.with-search) .shell-head > .top-search.top-key { display: none; }", css);      // no search, no search key
    }

    // where the last key stands, on a page with no search: everything fits without a "⋮", so its room is not kept
    private static int Alone(string cls) => int.Parse(cls.Split(' ')[0][3..], System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("Jobs")]
    [InlineData("Finanzen")]
    [InlineData("Einstellungen.")]
    [InlineData("Ein recht langer Name von 30!!")]
    public void Without_a_menu_of_its_own_the_last_key_needs_no_room_for_one(string name)
    {
        foreach (var back in new[] { false, true })
            for (var keys = 1; keys <= 4; keys++)
            {
                var with = new BarFit(2, name, back);
                var fit = new BarFit(2, name, back) { Alone = keys };
                for (var place = 1; place < keys; place++) Assert.Equal(with.Key(place), fit.Key(place));      // the earlier keys stay as they were
                var last = Alone(fit.Key(keys));
                Assert.Equal(Math.Min(BarFit.Step(fit.Width(2 + keys)), BarFit.Step(keys == 1 ? fit.MainWidth : fit.Width(3 + keys))), keys == 1 ? Alone(fit.Main()) : last);
                Assert.Equal(BarFit.Step(fit.Width(2 + keys)), Alone(fit.Rest()));                              // the "⋮" goes where all of it stands
                foreach (var screen in new[] { 360, 375, 430 })
                    if (BarFit.Step(fit.Width(2 + keys)) <= screen) Assert.True(Alone(fit.Key(keys)) <= screen);
            }
    }

    [Fact]
    public void A_short_name_with_a_way_back_keeps_two_actions_on_375_px()
    {
        var fit = new BarFit(2, "Finanzen", back: true) { Alone = 2 };
        Assert.True(Alone(fit.Key(2)) <= 375);
        Assert.EndsWith("ks-" + BarFit.Step(fit.Width(5)), fit.Key(2));            // a page with a search keeps the room of the "⋮"
        Assert.True(BarFit.Step(new BarFit(2, "Finanzen", back: true).Width(5)) > 375);
    }

    [Fact]
    public void A_page_whose_search_stays_in_the_page_keeps_no_room_for_a_search_key()
    {
        var fit = new BarFit(2, "Debian-System", back: true) { Alone = 2, NoSearch = true };
        Assert.DoesNotContain("ks-", fit.Key(2)); Assert.DoesNotContain("ks-", fit.Rest());
        Assert.Equal("kw-" + BarFit.Step(fit.Width(4)), fit.Key(2));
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

    [Fact]
    public void A_name_that_may_shrink_keeps_two_keys_of_a_detail_page_on_375_px()
    {
        var fit = new BarFit(2, "Debian-System", back: true) { Alone = 2, NoSearch = true, Small = true };
        Assert.True(Alone(fit.Key(2)) <= 375, fit.Key(2));
    }

    [Fact]
    public void A_part_in_place_of_the_name_asks_for_its_own_room_and_the_keys_give_way()
    {
        // the calendar's date and view: at 375 px the main action stands, everything else is behind the "⋮"
        var fit = new BarFit(2, "Kalender", back: false, slot: 190);
        Assert.True(BarFit.Step(fit.MainWidth) <= 375);
        Assert.True(fit.Width(5) > 430);
        Assert.True(new BarFit(2, "Kalender", back: false).Width(5) <= 375);
    }
}
