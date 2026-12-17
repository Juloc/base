#pragma warning disable CS0618 // the old string kinds are tested here on purpose
using Base.Ui;

namespace Base.Tests;

/// <summary>The badge (KIT-05, decision 422): a state kind has the icon of its kind by itself, a neutral badge has none, the caller may name or remove the icon, and Fixed gives a column one width.</summary>
public class BadgeTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("t.a", "Active")]));

    private static string Icon(string name) => "<svg class=\"icon\" aria-hidden=\"true\" focusable=\"false\"><use href=\"/a/test/icons.svg#" + name + "\"></use></svg>";

    [Theory]
    [InlineData("ok", "ok", "check-circle")]
    [InlineData("warn", "gone", "alert")]
    [InlineData("danger", "danger", "x-circle")]
    [InlineData("fail", "fail", "x-circle")]
    [InlineData("accent", "wait", "clock")]
    [InlineData("no", "no", "pause")]
    public void A_state_kind_has_the_icon_of_its_kind(string kind, string css, string icon) =>
        Assert.Equal(" <span class=\"badge " + css + "\">" + Icon(icon) + "Active</span> ", Render(new Badge("t.a", kind)));

    [Fact]
    public void A_neutral_badge_is_a_label_and_has_no_icon_unless_the_caller_names_one()
    {
        Assert.Equal(" <span class=\"badge no\">Active</span> ", Render(Badge.Neutral("t.a")));
        Assert.Equal(" <span class=\"badge no\">Active</span> ", Render(Badge.Neutral("t.a")));
        Assert.Equal(" <span class=\"badge no\">" + Icon("key") + "Active</span> ", Render(new Badge("t.a", BadgeKind.Neutral) { IconName = Ic.Key }));
        Assert.Equal(" <span class=\"badge ok\">Active</span> ", Render(new Badge("t.a", BadgeKind.Ok) { IconName = "" }));      // the empty name takes the icon away
    }

    [Fact]
    public void Fixed_adds_one_class_so_the_badges_of_a_column_are_even() =>
        Assert.Equal(" <span class=\"badge ok fixed\">" + Icon("check-circle") + "Active</span> ", Render(new Badge("t.a", BadgeKind.Ok) { Fixed = true }));

    [Fact]
    public void Every_icon_a_badge_uses_is_in_the_sprite() =>
        Assert.All(new[] { "ok", "warn", "danger", "fail", "accent", "no", "info" }, k => Assert.True(IconSprite.Has(Badge.IconOf(k)!), k));
}
