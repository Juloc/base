using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The foldable groups of the side menu (decision 876): the check of Under at start, and the markup: one open group for the current page, aria-expanded right, every place reachable without script.</summary>
public class NavGroupTests
{
    private static Place P(string path, string? under = null) => new(path, "t." + path.Trim('/').Replace('/', '.'), Ic.Search, "") { Under = under };

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("t.d", "Discover"), ("t.l", "Library"), ("t.d.a", "All"), ("t.d.m", "Movies"), ("t.l.a", "All"), ("t.l.m", "Movies")]));

    [Fact]
    public void Under_must_name_an_existing_place_that_has_no_head_of_its_own()
    {
        var ok = new[] { P("/d"), P("/d/a", "/d"), P("/d/m", "/d"), P("/x") };
        NavGroups.Check(ok);
        Assert.True(NavGroups.IsHead(ok, ok[0]));
        Assert.False(NavGroups.IsHead(ok, ok[3]));
        Assert.False(NavGroups.IsHead(ok, ok[1]));
        Assert.Equal(["/d/a", "/d/m"], NavGroups.Under(ok, ok[0]).Select(p => p.Path));
        NavGroups.Check([P("/a"), P("/b")]);                                                       // no group: nothing to check

        var missing = Assert.Throws<ArgumentException>(() => NavGroups.Check([P("/d/a", "/nowhere")]));
        Assert.Contains("/d/a", missing.Message); Assert.Contains("/nowhere", missing.Message);
        var deep = Assert.Throws<ArgumentException>(() => NavGroups.Check([P("/a"), P("/b", "/a"), P("/c", "/b")]));
        Assert.Contains("one level", deep.Message);
        Assert.Throws<ArgumentException>(() => new ShellInfo("App", new Glyph("<path d=\"M0 0\"/>"), [P("/d/a", "/nowhere")], false));    // the shell refuses it at start
    }

    [Fact]
    public void The_group_of_the_current_page_is_open_and_the_others_are_closed_and_link_to_their_first_place()
    {
        var d = P("/d"); var dp = new[] { P("/d/a", "/d"), P("/d/m", "/d") };
        var l = P("/l"); var lp = new[] { P("/l/a", "/l"), P("/l/m", "/l") };
        var open = Render(new NavGroupView(d, dp, dp[1], "ng-d"));
        Assert.Single(Regex.Matches(open, @"class=""ng open"""));
        Assert.Contains("<button class=\"nav-item ng-head\" type=\"button\" aria-expanded=\"true\" aria-controls=\"ng-d-list\">", open);
        Assert.Single(Regex.Matches(open, @"aria-current=""page"""));
        Assert.Matches(@"<a class=""nav-item ng-sub"" href=""/d/m""[^>]*aria-current=""page""", open);
        Assert.Contains("role=\"group\"", open);

        var closed = Render(new NavGroupView(l, lp, dp[1], "ng-l"));
        Assert.DoesNotContain("open", closed);
        Assert.Contains("aria-expanded=\"false\"", closed);
        Assert.Matches(@"<a class=""nav-item ng-head"" href=""/l/a"" aria-expanded=""false"" aria-controls=""ng-l-list"">", closed);     // no script: the head leads to the first place
        Assert.Contains("href=\"/l/m\"", closed);                                                                                          // every place is a link
        Assert.DoesNotContain("aria-current", closed);
        Assert.DoesNotContain("<button", closed);
    }

    [Fact]
    public void A_place_shows_its_icon_only_when_it_or_its_head_asks()
    {
        var d = P("/d"); var dp = new[] { P("/d/a", "/d"), P("/d/m", "/d") with { Icon = Ic.Film, ShowIcon = true } };
        static int Icons(string html) => Regex.Matches(html, "<svg").Count;
        var plain = Render(new NavGroupView(d, [dp[0]], dp[0], "ng-d"));
        Assert.Equal(2, Icons(plain));                                                                  // the head's own and the chevron
        Assert.DoesNotContain("with-icons", plain);
        var one = Render(new NavGroupView(d, dp, dp[0], "ng-d"));
        Assert.Equal(3, Icons(one));
        Assert.Contains("class=\"ng-list with-icons\"", one); Assert.Contains("#film", one);
        Assert.Equal(4, Icons(Render(new NavGroupView(d with { ShowIcon = true }, dp, dp[0], "ng-d"))));
    }

    [Fact]
    public void A_head_that_keeps_the_place_is_a_link_to_the_same_place_of_its_group()
    {
        var d = P("/d"); var dp = new[] { P("/d/a", "/d"), P("/d/m", "/d"), P("/d/x", "/d") };
        var l = P("/l") with { KeepsPlace = true }; var lp = new[] { P("/l/a", "/l"), P("/l/m", "/l") };
        Assert.Equal("/l/m", NavGroups.Lead(l, lp, dp[1]).Path);
        Assert.Equal("/l/a", NavGroups.Lead(l, lp, dp[2]).Path);              // no such place under this head: its first
        Assert.Equal("/l/a", NavGroups.Lead(l, lp, d).Path);                  // the page is no place of a group
        Assert.Equal("/l/a", NavGroups.Lead(l, lp, null).Path);
        Assert.Equal("/d/a", NavGroups.Lead(d, dp, lp[1]).Path);              // without the opt-in always the first
        Assert.Matches(@"<a class=""nav-item ng-head ng-link"" href=""/l/m"">", Render(new NavGroupView(l, lp, dp[1], "ng-l")));
        Assert.Contains("<button class=\"nav-item ng-head\" type=\"button\" aria-expanded=\"true\"", Render(new NavGroupView(l, lp, lp[0], "ng-l")));      // open: as any group
    }

    [Fact]
    public async Task The_side_menu_writes_the_group_of_the_page_open_the_phone_bar_has_the_head_only_and_the_menu_of_the_dots_lists_the_places()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with
        {
            Places = [.. o.Places.Select(p => p.Path is "/timeline" or "/files" ? p with { Under = "/more" } : p), new Place("/more", "items.new", Ic.Folder, o.Places.First(p => p.Path == "/files").Permission)],
        });
        var member = await kit.AddPersonAsync("Test Person", "member");
        async Task<string> Page(string url) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, member.Token)));

        var inside = await Page("/timeline");
        Assert.Single(Regex.Matches(inside, @"class=""ng open"""));
        Assert.Single(Regex.Matches(inside, @"<button class=""nav-item ng-head"" type=""button"" aria-expanded=""true"""));
        Assert.Matches(@"<a class=""nav-item ng-sub"" href=""/timeline""[^>]*aria-current=""page""", inside);
        Assert.Contains("<a class=\"nav-item ng-sub\" href=\"/files\"", inside);
        Assert.Contains("/NavGroup.css", inside); Assert.Contains("/NavGroup.js", inside);
        // the phone: the bar has no place under the head, the head leads to its first place and is marked, the menu of the dots lists the places under the head's name
        var bar = Regex.Match(inside, @"<nav class=""shell-tabs.*?</nav>", RegexOptions.Singleline).Value;
        Assert.Equal(3, Regex.Matches(bar, @"<a class=""tab""").Count);        // the settings are no slot (decision 1028); the two under the head are one
        Assert.Matches(@"<a class=""tab"" href=""/[a-z]+"" data-nav=""/[a-z]+"" aria-current=""page"">", bar);
        var menu = Regex.Match(inside, @"head-more-menu.*?</header>", RegexOptions.Singleline).Value;
        Assert.Contains("class=\"menu-label\"", menu); Assert.Contains("href=\"/timeline\"", menu); Assert.Contains("href=\"/files\"", menu);

        var outside = await Page("/overview");
        Assert.DoesNotContain("ng open", outside);
        Assert.Matches(@"<a class=""nav-item ng-head"" href=""/[a-z]+"" aria-expanded=""false""", outside);
        Assert.DoesNotContain("<button class=\"nav-item ng-head\"", outside);
    }
}
