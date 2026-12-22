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
        Assert.Contains("." + fit.Main() + " {", Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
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
        for (var place = 1; place <= 8; place++) Assert.Contains("." + fit.Key(place) + " {", css);
        Assert.Equal(896, BarFit.Step(5000));
        Assert.Contains("body:not(:has(.list-bar-search)) .shell-head > .top-search.top-key { display: none; }", css);      // no search, no search key
    }
}
