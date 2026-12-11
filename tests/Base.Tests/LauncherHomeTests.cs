using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>
/// The home screen of a phone's launcher (decision 466): the favourites in a grid and the pinned apps in the dock; a person who has chosen nothing still finds every app and a dock (the hub's desk was empty), and the strip at the
/// bottom edge that the swipe up starts from is there.
/// </summary>
public class LauncherHomeTests
{
    private static readonly TextSet En = Texts.Load(typeof(Page).Assembly)["en"];

    private static string Render(DeskState state, AppEntry[] apps, bool inline = false) =>
        HtmlWriterTests.Render((ref Html h) => new Launcher(state, apps, "/") { Inline = inline }.Write(ref h), En);

    private static AppEntry App(string id) => new(id, id.ToUpperInvariant(), $"/app-icons/{id}.svg", "/apps/" + id, "");

    private static readonly AppEntry[] Apps = [App("a"), App("b"), App("c"), App("d"), App("e"), App("f")];

    private static int Tiles(string html, string from, string to)
    {
        var start = html.IndexOf("l-" + from, StringComparison.Ordinal);
        var end = html.IndexOf("l-" + to, start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, from);
        return Regex.Matches(html[start..end], "<a class=\"tl\"").Count;
    }

    [Fact]
    public void An_empty_desk_shows_every_app_on_the_home_screen_and_the_first_four_in_the_dock()
    {
        var html = Render(DeskState.Empty, Apps);
        Assert.Equal(6, Tiles(html, "fav", "dock"));
        Assert.Equal(4, Tiles(html, "dock", "edge"));
        Assert.Contains("class=\"l-edge\"", html);
    }

    [Fact]
    public void Chosen_favourites_and_pinned_apps_are_what_shows()
    {
        var html = Render(DeskState.Empty with { Favourites = ["b", "gone"], Pinned = ["c", "a"] }, Apps);
        Assert.Equal(1, Tiles(html, "fav", "dock"));
        Assert.Equal(2, Tiles(html, "dock", "edge"));
    }

    [Fact]
    public void The_inline_launcher_of_the_catalogue_has_no_edge_strip()
    {
        Assert.DoesNotContain("l-edge", Render(DeskState.Empty, Apps, inline: true));
    }
}
