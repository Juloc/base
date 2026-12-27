using Base.Web;
using Microsoft.AspNetCore.Builder;
using StartApp;

namespace Base.Tests;

/// <summary>
/// An app page in the frame of the hub's desk on a phone (decision 851) is written with the class <c>hub-framed</c>, which keeps the place of its back arrow (Return.css). A visit on its own,
/// a frame nobody may frame, and a frame of the page's own origin never get it.
/// </summary>
public class HubFramedTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Action<WebApplicationBuilder> Platform(string origin) => b => b.Configuration[PlatformEnv.FrameAncestorsVar] = origin;

    private static HttpRequestMessage Get(StartAppKit kit, string path, string token, string? dest, string? site)
    {
        var r = kit.Get(path, token);
        if (dest is not null) r.Headers.Add("Sec-Fetch-Dest", dest);
        if (site is not null) r.Headers.Add("Sec-Fetch-Site", site);
        return r;
    }

    private static async Task<bool> Has(StartAppKit kit, string token, string? dest, string? site) =>
        (await (await kit.Client.SendAsync(Get(kit, "/people", token, dest, site), Ct)).Content.ReadAsStringAsync(Ct)).Contains("hub-framed");

    [Fact]
    public async Task A_page_in_the_frame_of_another_origin_that_may_frame_it_is_marked_and_nothing_else_is()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, configure: Platform("https://hub.example.com"));
        var admin = await kit.AddPersonAsync("root", "admin");
        Assert.True(await Has(kit, admin.Token, "iframe", "cross-site"));
        Assert.True(await Has(kit, admin.Token, "iframe", "same-site"));
        Assert.False(await Has(kit, admin.Token, "iframe", "same-origin"));       // the app's own windows are the desk's own case (decision 507)
        Assert.False(await Has(kit, admin.Token, "document", "none"));            // a direct visit keeps its bar of places
        Assert.False(await Has(kit, admin.Token, null, null));
    }

    [Fact]
    public async Task A_page_that_nobody_may_frame_is_not_marked()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var admin = await kit.AddPersonAsync("root", "admin");
        Assert.False(await Has(kit, admin.Token, "iframe", "cross-site"));
    }
}

/// <summary>The bar of places never goes away inside the hub (decision 1077): no style hides it for a framed page, and the frame's name only tells <c>baseDesk.open</c> that a phone has one screen.</summary>
public class FramedBarTests
{
    [Fact]
    public void No_style_hides_the_bar_of_places_of_a_framed_page()
    {
        var css = Repo.AllCss();
        Assert.DoesNotContain("in-phone-shell", css);
        Assert.DoesNotMatch(@"hub-framed[^{}]*\.pill[^{}]*\{[^}]*display:\s*none", css);
        Assert.Contains("window.name === 'b-phone-shell'", File.ReadAllText(Repo.Path_("src", "Base.Ui", "Kit", "dock.js")));
        Assert.Contains("frameName(matchMedia(PHONE).matches)", File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "DeskFrame", "Desk.js")));
    }
}
