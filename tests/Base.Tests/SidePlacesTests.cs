using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web.Catalogue;
using Base.Web.Desk;

namespace Base.Tests;

/// <summary>A place with its own side list and the parts of the store's second look (decision 956): the list in the side menu and in a window of the desk, chips with a category colour, the shelf's title above its well, a row's key and "⋮", a banner's "⋮" and titled steps.</summary>
public class SidePlacesTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static Task<StartAppKit> Kit(TestDb db, bool desk) => StartAppKit.StartAsync(db, options: o =>
    {
        var permission = o.Places.First(p => p.Path == "/files").Permission;
        return o with
        {
            Desk = desk ? new DeskOptions { OwnPlaces = true } : o.Desk,
            Connect = desk ? StartApp.StartAppHost.ConnectDemo : o.Connect,
            Places =
            [
                .. o.Places.Where(p => p.Path is not ("/timeline" or "/files")),
                new Place("/files", "items.new", Ic.Folder, permission) { SideList = true },
                new Place("/files", "items.new", Ic.Folder, permission, SubKey: "items.new") { Under = "/files" },
                new Place("/timeline", "items.new", Ic.Clock, permission) { Under = "/files" },
            ],
        };
    });

    [Fact]
    public async Task A_head_with_its_own_side_list_swaps_the_side_menu_on_its_pages_and_stands_as_a_plain_place_elsewhere()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await Kit(db, desk: false);
        var member = await kit.AddPersonAsync("Test Person", "member");
        async Task<string> Page(string url) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, member.Token)));

        var inside = await Page("/timeline");
        var side = Regex.Match(inside, @"<aside class=""side"".*?</aside>", RegexOptions.Singleline).Value;
        Assert.Contains("nav-back", side);
        Assert.Equal(2, Count(side, "class=\"nav-item nav-area\""));
        Assert.Matches(@"<a class=""nav-item nav-area"" href=""/timeline""[^>]*aria-current=""page""", side);
        Assert.DoesNotContain("ng-head", side);
        Assert.Contains("href=\"/files\"", Regex.Match(inside, @"head-more-menu.*?</header>", RegexOptions.Singleline).Value);          // a phone: its places in the "⋮"
        Assert.Matches(@"<a class=""tab"" href=""/files"" data-nav=""/files"" aria-current=""page"">", inside);                        // and the bar marks the head

        var head = await Page("/files");
        Assert.Matches(@"<a class=""nav-item nav-area"" href=""/files""[^>]*aria-current=""page""", head);

        var outside = await Page("/overview");
        var menu = Regex.Match(outside, @"<aside class=""side"".*?</aside>", RegexOptions.Singleline).Value;
        Assert.DoesNotContain("nav-area", menu);
        Assert.DoesNotContain("ng-head", menu);
        Assert.Contains("href=\"/files\"", menu);
    }

    [Fact]
    public async Task In_a_window_of_the_desk_the_side_list_stands_beside_the_page_without_a_search()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await Kit(db, desk: true);
        var member = await kit.AddPersonAsync("Test Person", "member");
        async Task<string> Window(string url)
        {
            var request = kit.Get(url, member.Token);
            request.Headers.Add("Sec-Fetch-Dest", "iframe"); request.Headers.Add("Sec-Fetch-Site", "same-origin");
            return await StartAppKit.Html(await kit.Client.SendAsync(request));
        }

        var list = Regex.Match(await Window("/timeline"), @"<aside class=""win-side places"".*?</aside>", RegexOptions.Singleline).Value;
        Assert.Equal(2, Count(list, "class=\"nav-item nav-area\""));
        Assert.DoesNotContain("type=\"search\"", list);
        Assert.DoesNotContain("win-side", await Window("/overview"));
    }

    [Fact]
    public void A_chip_can_wear_a_category_colour()
    {
        var html = Render(new Chips("viewswitch.label", new Chip("/x?c=a", null, On: true, Text: "A", IconName: Ic.Folder, Cat: 3)));
        Assert.Contains("class=\"chip on hue cat-3\"", html);
        Assert.Throws<ArgumentException>(() => Render(new Chips("viewswitch.label", new Chip("/x", null, Text: "A", Cat: 8))));
    }

    [Fact]
    public void A_shelf_s_title_stands_above_its_well()
    {
        var html = Render(new AppShelf("Apps", [new ShelfApp("one", "/a")]));
        Assert.True(html.IndexOf("as-head", StringComparison.Ordinal) < html.IndexOf("as-well", StringComparison.Ordinal));
        Assert.Contains("class=\"as-shelf\"", html);
    }

    [Fact]
    public void A_row_can_have_a_link_key_a_menu_and_a_confirming_update()
    {
        var more = new Menu("shell.head_more", MenuItem.Link("common.back", "/store/files/uninstall", dialog: true));
        var row = Render(new UpdateList([new UpdateRow("Files", "/store/files") { To = "1.0.0", Open = new LinkButton("/store/files", "common.back"), More = more }]));
        Assert.Contains("ur-more", row);
        Assert.Contains("href=\"/store/files/uninstall\"", row);
        var update = Render(new UpdateList([new UpdateRow("Todo", "/store/todo") { From = "1", To = "2", ActionAddress = "/store/todo/reinstall", Confirms = "store.reinstall" }]));
        Assert.Contains("value=\"store.reinstall\"", update);
    }

    [Fact]
    public void A_banner_can_have_a_menu_and_steps_can_have_their_own_titles()
    {
        var hero = Render(new MediaHero("t", "") { Menu = [MenuItem.Link("common.back", "/x/y", dialog: true)] });
        Assert.Contains("media-hero-more", hero);
        Assert.Contains("has-menu", hero);
        var view = new StepTimelineView("running", [new("catalog", "done", "") { Title = "Look up" }, new("start", "running", "") { Title = "Start" }], "Working");
        var steps = Render(new StepTimeline(view, "/x/timeline"));
        Assert.Contains("Look up", steps);
        Assert.Equal(2, Count(steps, "ud-step "));
        Assert.Throws<ArgumentException>(() => new StepTimelineView("running", [new("catalog", "done", "")], "x"));
        Assert.Equal("catalog", StepTimelineView.FromJson(view.ToJson() ).Steps[0].Key);
    }
}
