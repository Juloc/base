using System.Net;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;

namespace Base.Tests;

/// <summary>A page with <c>WithoutHead()</c> writes its own heading: the shell's first row writes no title for it (so it stands once); a normal page still gets it, and the document title stays.</summary>
public class WithoutHeadTests
{
    [Page("/probe-headless", Permissions.Session)]
    public sealed class HeadlessProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title").WithoutHead();
    }

    [Page("/probe-headed", Permissions.Session)]
    public sealed class HeadedProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title");
    }

    [Fact]
    public async Task A_page_without_a_head_writes_no_shell_title_and_a_normal_page_still_does()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(HeadlessProbePage) || t == typeof(HeadedProbePage), typeof(WithoutHeadTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");
        var ct = TestContext.Current.CancellationToken;

        var headless = await kit.Client.SendAsync(kit.Get("/probe-headless", person.Token), ct);
        Assert.Equal(HttpStatusCode.OK, headless.StatusCode);
        var headlessHtml = await headless.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("shell-title", headlessHtml.Split("<body", 2)[1]);
        Assert.Contains("<title>", headlessHtml);                       // the document title stays

        var headed = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-headed", person.Token), ct));
        Assert.Contains("class=\"shell-title\"", headed);
    }

    [Fact]
    public void On_a_computer_an_empty_first_row_is_not_drawn_even_when_the_page_has_a_way_back()
    {
        // the first row never draws its back key on a computer, so a page with a way back, no title and no actions (a details page with WithoutHead) must not keep an empty row above it
        var topBar = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
        Assert.Contains(".shell:not(.topbar, .in-desk) > .shell-body > .shell-head:not(:has(> .shell-title, > .top-slot > :not(.slot-phone), > .top-acts)), ", topBar);     // a phone-only slot (Jularr's medium switch) does not keep the row either
        Assert.DoesNotContain(".shell-head:not(.has-back, :has(", topBar);
        var notify = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Notify", "Notify.css"));
        Assert.Contains(".shell-head > :not(.head-bell, .menu), .shell-head.has-back .shell-title { display: none; }", notify);     // the reason: the back key is hidden there
    }
}
