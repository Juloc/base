using Base.Service;
using Base.Ui;

namespace Base.Tests;

/// <summary><c>PageBody.Action</c> feeds the page's one list of actions (decision 1091): the key stands in the frame's bar and dock, never in the page's head; a "Back" is refused (the arrow is).</summary>
public class PageActionPageTests
{
    [Page("/probe-action", Permissions.Session)]
    public sealed class ActionPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title").Action(new LinkButton("/probe-new", "common.save", true) { IconName = Ic.Check });
    }

    [Fact]
    public async Task An_action_of_the_page_stands_in_the_bar_and_the_dock_not_in_the_head()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(ActionPage), typeof(PageActionPageTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-action", person.Token), TestContext.Current.CancellationToken));

        Assert.DoesNotContain("page-actions", html);
        var head = html[html.IndexOf("<header class=\"shell-head", StringComparison.Ordinal)..html.IndexOf("</header>", StringComparison.Ordinal)];
        Assert.Contains("class=\"top-acts\"", head);
        Assert.Contains("href=\"/probe-new\"", head);
        Assert.Contains("actions-dock", html);
        Assert.Contains("href=\"/probe-new\"", html[html.IndexOf("actions-dock", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void Back_is_no_action_of_a_page() => Assert.Throws<ArgumentException>(() => new PageBody().Action(new LinkButton("/x", "common.back")));
}
