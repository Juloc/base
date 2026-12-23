using System.Text.RegularExpressions;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>The person's own entries in the menu (decision 946): each person sees only their own, the group of the page is open, everything is a link without script, a failing provider breaks nothing, names are text.</summary>
public class PersonMenuTests
{
    private static MenuFold Account(string id, string name, int unread, params string[] folders) =>
        new(id, Ic.User, [new MenuEntry($"/box/{id}/inbox", "nav.items") { Badge = MenuBadge.Of(unread, MenuBadgeTone.Quiet) }, new MenuEntry($"/box/{id}/sent", "nav.files")], Text: name)
        {
            Badge = MenuBadge.Of(unread, MenuBadgeTone.Quiet),
            Inner = folders.Length == 0 ? null : new MenuFold(id + "-f", Ic.Folder, [.. folders.Select((f, i) => new MenuEntry($"/box/{id}/f{i}", Text: f))], "nav.files"),
        };

    private sealed class Menus(Func<Caller, IReadOnlyList<MenuFold>> make) : IPersonMenu
    {
        public IReadOnlyList<MenuFold> For(Caller caller) => make(caller);
    }

    private static readonly (string, string)[] Words = [("nav.items", "Inbox"), ("nav.files", "Folders"), ("shell.badge_attention", "new")];

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(Words));

    [Fact]
    public void The_group_of_the_page_is_open_with_its_inner_group_and_every_other_one_is_a_link()
    {
        MenuFold[] folds = [Account("a1", "Private", 5, "Family", "Bills"), Account("b2", "Work", 0)];
        var html = Render(new PersonMenuNav(folds, "/box/a1/f1/some-mail?x=1"));
        Assert.Equal(2, Regex.Matches(html, @"class=""ng pm open""").Count);                                      // the account and its folders
        Assert.Matches(@"<a class=""nav-item ng-sub"" href=""/box/a1/f1""[^>]*aria-current=""page""", html);
        Assert.Single(Regex.Matches(html, "aria-current"));
        Assert.Matches(@"<a class=""nav-item ng-head"" href=""/box/b2/inbox"" aria-expanded=""false""", html);
        Assert.Null(PersonMenus.Current(folds, "/box/a1"));                                                       // no entry: nothing is marked
        Assert.Null(PersonMenus.Current(folds, "/box/a1/f11"));                                                   // a longer name is another folder
    }

    [Fact]
    public void Names_are_text_and_the_page_for_a_phone_folds_without_script()
    {
        MenuFold[] folds = [Account("a1", "<b>Mia & Bo</b>", 120, "\"x\"")];
        foreach (var html in new[] { Render(new PersonMenuNav(folds, null)), Render(new PersonMenuList(folds)) })
        {
            Assert.DoesNotContain("<b>Mia", html);
            Assert.Contains("&lt;b&gt;Mia &amp; Bo", html);
            Assert.Contains("99+", html); Assert.Contains("nv-quiet", html);
        }
        Assert.Contains("title=\"The insurance of the house\"", Render(new PersonMenuNav([Account("a1", "A", 0, "The insurance of the house")], null)));
        var list = Render(new PersonMenuList([.. folds, Account("b2", "Work", 1)], "b2"));
        Assert.Single(Regex.Matches(list, @"<details class=""pm-card"" open"));
        Assert.Matches(@"<details class=""pm-card"" open(="""")?><summary[^>]*>.*Work", list);
        Assert.Contains("href=\"/box/a1/f0\"", list);
    }

    [Fact]
    public async Task Each_person_sees_their_own_groups_the_phone_sees_the_place_and_a_provider_that_throws_shows_the_place()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var fail = false;
        await using var kit = await StartAppKit.StartAsync(db, configure: b => b.Services.AddSingleton<IPersonMenu>(new Menus(c => fail ? throw new InvalidOperationException() : c.Name == "Mia" ? [Account("a1", "Private", 3, "Family")] : [])),
            options: o => o with { Places = [.. o.Places.Select(p => p.Path == "/timeline" ? p with { PersonMenu = true, BarKey = "nav.files" } : p)] });
        var mia = await kit.AddPersonAsync("Mia", "member");
        var bo = await kit.AddPersonAsync("Bo", "member");
        async Task<(string Side, string Bar)> Page(string token)
        {
            var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/overview", token)));
            return (Regex.Match(html, @"<aside class=""side"".*?</aside>", RegexOptions.Singleline).Value, Regex.Match(html, @"<nav class=""shell-tabs.*?</nav>", RegexOptions.Singleline).Value);
        }
        var hers = await Page(mia.Token);
        Assert.Contains("href=\"/box/a1/inbox\"", hers.Side); Assert.Contains("Family", hers.Side);
        Assert.DoesNotContain("data-nav=\"/timeline\"", hers.Side);
        Assert.Matches("href=\"/timeline\".*?<span>(Files|Dateien)</span>", hers.Bar); Assert.DoesNotContain("/box/", hers.Bar);
        var his = await Page(bo.Token);
        Assert.DoesNotContain("/box/", his.Side); Assert.Contains("data-nav=\"/timeline\"", his.Side);
        fail = true;
        Assert.Contains("data-nav=\"/timeline\"", (await Page(mia.Token)).Side);
    }

    [Fact]
    public async Task A_page_that_names_an_entry_marks_that_one_alone()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, configure: b => b.Services.AddSingleton<IPersonMenu>(new Menus(_ => [Account("a1", "Private", 3)])));
        var mia = await kit.AddPersonAsync("Mia", "member");
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        await request.ResolveCallerAsync(mia.Token, TestContext.Current.CancellationToken);
        var info = new ShellInfo("App", new Glyph("<path d=\"M0 0\"/>"), [new Place("/", "t", Ic.Search, Permissions.Session), new Place("/accounts", "t", Ic.User, Permissions.Session, Also: ["/box"]) { PersonMenu = true }], false);
        Assert.Equal(1, ShellFrame.Current(info, request, "/mail/7", "/box/a1/inbox"));
        Assert.Equal(1, ShellFrame.Current(info, request, "/box/a1/inbox"));
        Assert.Equal(0, ShellFrame.Current(info, request, "/mail/7", "/boxes"));          // no entry and no place: as without a name
        Assert.Equal(0, ShellFrame.Current(info, request, "/mail/7", "/"));
    }

    [Fact]
    public void Only_one_ordinary_place_holds_them()
    {
        static Place P(string path) => new(path, "t", Ic.Search, "");
        Assert.Throws<ArgumentException>(() => new ShellInfo("App", new Glyph("<path d=\"M0 0\"/>"), [P("/a") with { PersonMenu = true }, P("/b") with { PersonMenu = true }], false));
        Assert.Throws<ArgumentException>(() => new ShellInfo("App", new Glyph("<path d=\"M0 0\"/>"), [P("/a") with { PersonMenu = true, Foot = true }], false));
        _ = new ShellInfo("App", new Glyph("<path d=\"M0 0\"/>"), [P("/a") with { PersonMenu = true }, P("/b")], false);
    }
}
