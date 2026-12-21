using Base.Web;
using Microsoft.AspNetCore.Builder;
using StartApp;

namespace Base.Tests;

/// <summary>
/// An app page in the frame of the hub's desk on a phone (decision 851): the shell's three buttons are the navigation, so the page is written with the class <c>hub-framed</c> (the stylesheet then leaves out its bottom bar of places). A visit on its own,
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

/// <summary>The bar of places is left out only for the phone shell's frame: the stylesheet needs the class Dock.js sets from the frame's name, and the desk names its frames only on a phone.</summary>
public class PhoneShellFrameTests
{
    [Fact]
    public void The_pill_is_hidden_only_when_the_frame_is_the_phone_shells_and_kit_js_reads_the_same_name()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Kit", "kit.css"));
        Assert.Contains("html.in-phone-shell .shell.hub-framed .pill { display: none; }", css);
        Assert.DoesNotContain("}\n@media (max-width: 599px) { .shell.hub-framed .pill", css);
        Assert.Contains("window.name === 'b-phone-shell'", File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Dock", "Dock.js")));
        Assert.Contains("frameName(matchMedia(PHONE).matches)", File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "DeskFrame", "Desk.js")));
    }
}
