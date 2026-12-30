using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Desk;
using StartApp;

namespace Base.Tests;

/// <summary>The pinned machines of the taskbar (decision 969) stand in the page at first paint, so nothing appears after the load (decision 878).</summary>
public class DeskMachineTests
{
    private static readonly AppEntry[] Apps =
    [
        new("todo", "Todo", "/icon.svg", "/probe-machines"), new("calendar", "Calendar", "/icon.svg", "/probe-machines"), new("notes", "Notes", "/icon.svg", "/probe-machines"),
        new("files", "Files", "/icon.svg", "/probe-machines"), new("remote", "Remote", "/icon.svg", "/probe-machines"),
    ];

    [Page("/probe-machines", Permissions.Session, Workspace = Workspace.Desktop)]
    public sealed class MachineProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

        public override void Define(PageBody page) => page.Title("settings.title").Desktop(new DeskFrame(
            DeskState.Empty with { Machines = [new DeskMachine("remote", "/s/nas", "NAS", 2, "NA", "desktop")] }, Apps, "/probe-machines") { RemoteApp = "remote" });
    }

    [Fact]
    public async Task A_closed_machine_and_the_Remote_apps_key_are_written_by_the_server()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { Desk = new DeskOptions(), Connect = StartAppHost.ConnectDemo },
            map: app => app.MapPages(t => t == typeof(MachineProbePage), typeof(DeskMachineTests).Assembly));
        var who = await kit.AddPersonAsync("mia", "member", "en");
        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-machines", who.Token), TestContext.Current.CancellationToken));

        // the pale mark, with the name Desk.js finds it by and reads it out with
        Assert.Matches("""<button class="d-gk d-gpin"[^>]* data-machine="remote\|/s/nas"[^>]* aria-label="NAS [^"]*Pinned" """.TrimEnd(), html);
        Assert.Matches("""<span class="mk cat-2" data-l="NA" aria-hidden="true">""", html);
        // the Remote app is not pinned (the first four are), so its key stands beside the pins as one that is not
        Assert.Matches("""<b-context[^>]*class="[^"]*d-item d-remote-key[^"]*"[\s\S]*?<a class="d-dk"[^>]* data-app="remote"[^>]* data-extra""", html);
    }
}
