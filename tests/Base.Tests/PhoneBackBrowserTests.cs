using Base.Service;
using Base.Ui;
using Base.Web.Desk;
using Microsoft.AspNetCore.Builder;
using StartApp;

namespace Base.Tests;

/// <summary>The phone's Back after a reload of the desk (decision 1135), in a real browser: the frame has no history then, and each press goes one level up in the program, and with none left home.</summary>
public partial class SoftNavBrowserTests
{
    [Page("/probe-back", Permissions.Session, Workspace = Workspace.Desktop)]
    public sealed class BackProbePage : Base.Ui.Page
    {
        private string? _open;
        public override ValueTask Load(PageContext c) { _open = c.Query("open"); return ValueTask.CompletedTask; }
        public override void Define(PageBody page)
        {
            var app = new AppEntry("home", "Home", "/icon.svg", "/probe/probe-back");
            var window = new DeskWin(app, new DeskWindow("home", "/people", 0.1, 0.1, 0.5, 0.5, "normal"), new Text("")) { Live = true };      // what a host writes from the stored layout
            page.Title("settings.title").Desktop(new DeskFrame(DeskState.Empty, [app], "/probe/probe-back") { Windows = [window], Places = app, Open = _open });
        }
    }

    [Fact]
    public async Task On_a_phone_the_first_back_after_a_reload_goes_one_level_up_each_time_and_then_home()
    {
        await using var page = await Page.OpenAsync(role: "admin",
            options: o => o with { Desk = new DeskOptions { OwnPlaces = true }, Connect = StartAppHost.ConnectDemo },
            map: app => app.MapGroup("/probe").MapPages(t => t == typeof(BackProbePage), typeof(SoftNavBrowserTests).Assembly));
        await page.WidthAsync(390, 844);
        const string frame = "document.querySelector('b-desk iframe').contentWindow";
        const string front = "document.querySelector('b-desk').classList.contains('sw-app')";
        await page.LoadAsync("/probe/probe-back?open=/people", 390);
        await page.UntilAsync($"{front} && {frame}.document.querySelector('a[href^=\"/people/\"]')");
        await page.RunAsync($"{frame}.document.querySelector('a[href^=\"/people/\"]').click()");
        await page.UntilAsync("/^\\/people\\/./.test(document.querySelector('b-desk .d-win[data-at]')?.dataset.at ?? '')");
        await page.LoadAsync("/probe/probe-back", 390);
        await page.UntilAsync($"{front} && {frame}.location.pathname.startsWith('/people/') && {frame}.document.readyState === 'complete'");
        await Task.Delay(500, TestContext.Current.CancellationToken);        // the page's word of its way back

        await page.ClickAsync(".p-nav .p-back");
        await page.UntilAsync($"{frame}.location.pathname === '/people' && {frame}.document.readyState === 'complete' && {front}");
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await page.ClickAsync(".p-nav .p-back");
        await page.UntilAsync($"{frame}.location.pathname === '/administration' && {frame}.document.readyState === 'complete' && {front}");        // the list's own way back
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await page.ClickAsync(".p-nav .p-back");
        await page.UntilAsync($"!{front}");        // nothing above it: the home screen, the program stays open
        Assert.Equal("/probe/probe-back", await page.TextAsync("location.pathname"));
    }
}
