using Base.Ui;

namespace Base.Tests;

/// <summary>The phone frame an app may opt into: its own places in the bar plus "More" (a sheet with the whole menu), and the parts for the phone's top bar. An app that opts into nothing has the frame as before.</summary>
public partial class ShellTests
{
    private static Func<Base.Web.BaseAppOptions, Base.Web.BaseAppOptions> WithPhoneBar() =>
        o => o with { Places = [.. o.Places, new Place("/pb1", "nav.items", Ic.Plus, "items.read") { PhoneBar = true }, new Place("/pb2", "nav.items", Ic.Star, "items.read") { PhoneBar = true }] };

    [Fact]
    public async Task An_app_that_names_its_phone_bar_gets_those_places_and_More_that_opens_the_whole_menu_as_a_sheet_and_other_apps_are_unchanged()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _) = await StartAsync(db, WithPhoneBar());
        await using var _ = kit;
        var html = await Page(kit, "/", member);
        var pill = html[html.IndexOf("<nav class=\"shell-tabs", StringComparison.Ordinal)..];
        pill = pill[..pill.IndexOf("</nav>", StringComparison.Ordinal)];
        var slots = System.Text.RegularExpressions.Regex.Matches(pill, "<a class=\"tab\" href=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(["/pb1", "/pb2"], slots);                                        // only the places that named themselves
        Assert.Contains("class=\"tab tab-more\" href=\"#shell-more\"", pill);        // and the last key opens the sheet
        Assert.True(pill.IndexOf("tab-more", StringComparison.Ordinal) > pill.IndexOf("/pb2", StringComparison.Ordinal));
        Assert.DoesNotContain("shell-tabs many", pill);
        var sheet = html[html.IndexOf("id=\"shell-more\"", StringComparison.Ordinal)..];
        Assert.Contains("class=\"nav more-nav\"", sheet);
        Assert.Contains("href=\"/overview\"", sheet);                                 // a place that is not in the bar
        Assert.Contains("href=\"/settings\"", sheet);                                 // the foot
        Assert.Contains("href=\"/pb1\"", sheet);
        // the side list of a wide screen is the same as ever
        Assert.Contains("href=\"/overview\"", html[html.IndexOf("<aside class=\"side\">", StringComparison.Ordinal)..html.IndexOf("</aside>", StringComparison.Ordinal)]);
        // an app that names nothing: no More key, no sheet
        await using var db2 = await TestDb.CreateAsync(migrate: false);
        var (kit2, member2, _) = await StartAsync(db2);
        await using var _2 = kit2;
        var plain = await Page(kit2, "/", member2);
        Assert.DoesNotContain("tab-more", plain);
        Assert.DoesNotContain("shell-more", plain);
    }

    [Fact]
    public void The_top_bar_part_is_for_the_phone_only_and_keeps_no_empty_first_row_on_a_computer()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
        Assert.Contains("> .top-slot > :not(.slot-phone)", css);                         // a head that holds only such a part is not drawn on a computer
        Assert.DoesNotContain(":has(> .shell-title, > .top-slot > *", css);             // the computer's first row asks for a part that is not for the phone alone
        Assert.Contains(".top-slot > .slot-phone { display: none; }", css);
        // on a phone the part is the left part of the bar, in place of the page's name and without the app icon
        Assert.Contains(".shell:not(.in-desk) .shell-head:has(> .top-slot > *) > :is(.head-brand, .shell-title, .grow) { display: none; }", css);
    }

    [Fact]
    public void A_page_without_a_name_in_the_bar_shows_the_app_there_and_never_an_empty_bar()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
        var phone = css[css.IndexOf("the page's name leads the bar", StringComparison.Ordinal)..];
        Assert.Contains(".shell-head:is(.has-back, :has(> .shell-title:not(:empty))) > .head-brand { display: none; }", phone);
        Assert.DoesNotContain(".shell-body > .shell-head > .head-brand { display: none; }", phone);
    }

    [Fact]
    public async Task Only_an_app_that_names_the_narrow_side_list_gets_the_attribute()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _) = await StartAsync(db, o => o with { Look = Look.Default with { Side = Side.Narrow } });
        await using var _ = kit;
        Assert.Contains("data-side=\"narrow\"", await Page(kit, "/", member));
        await using var db2 = await TestDb.CreateAsync(migrate: false);
        var (kit2, member2, _) = await StartAsync(db2);
        await using var _2 = kit2;
        Assert.DoesNotContain("data-side", await Page(kit2, "/", member2));
    }

    [Fact]
    public async Task An_app_with_its_own_icon_shows_it_in_the_brand_tile_and_other_apps_keep_the_glyph()
    {
        // the designed set (AppIcon): the rendered brand tile is the image of this origin (img-src 'self')
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _) = await StartAsync(db, o => o with { AppIcon = "finance" });
        await using var _ = kit;
        Assert.Contains("<span class=\"btile\"><img src=\"/icon.svg\" alt=\"\"></span>", await Page(kit, "/", member));
        // an app without its own icon keeps the drawn glyph
        await using var db2 = await TestDb.CreateAsync(migrate: false);
        var (kit2, member2, _) = await StartAsync(db2);
        await using var _2 = kit2;
        var plain = await Page(kit2, "/", member2);
        Assert.Contains("<span class=\"btile\">", plain);
        Assert.DoesNotContain("<span class=\"btile\"><img", plain);
        // an icon file in the app's wwwroot counts as its own icon too, and the tile drops its plate under an image
        var app = File.ReadAllText(Repo.Path_("src", "Base.Web", "BaseApp.cs"));
        Assert.Contains("OwnLogo = sp.GetService<IWebHostEnvironment>()?.WebRootFileProvider.GetFileInfo(\"icon.svg\").Exists == true", app);
        Assert.Contains(".btile:has(> img) { background: none; overflow: hidden; }", Repo.KitCss());
    }

    [Fact]
    public async Task An_app_without_places_says_so_and_a_phone_draws_no_empty_bar()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _) = await StartAsync(db, o => o with { Places = [.. o.Places.Select(p => p with { Foot = true })] });
        await using var _ = kit;
        Assert.Contains("<div class=\"pill no-tabs\">", await Page(kit, "/settings", member));
        await using var db2 = await TestDb.CreateAsync(migrate: false);
        var (kit2, member2, _) = await StartAsync(db2);
        await using var __ = kit2;
        Assert.DoesNotContain("no-tabs", await Page(kit2, "/settings", member2));
    }
}
