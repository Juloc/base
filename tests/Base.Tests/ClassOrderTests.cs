using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;

namespace Base.Tests;

/// <summary>
/// The writer takes the class names of an element together: a class after an attribute that followed a class throws, and the page answers 500. The order shows only when the branch that adds the second class runs.
/// </summary>
public class ClassOrderTests
{
    [Page("/probe-leaves", Permissions.Session)]
    public sealed class LeavingKeysPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title").Add(new ActionBar(null, null, new LinkButton("/probe-leaves", "common.save", true) { IconName = Ic.Check }));       // a key with an icon: it may leave the bar
    }

    [Fact]
    public async Task A_head_whose_actions_can_leave_the_bar_but_has_no_dots_of_its_own_is_rendered()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        // no AI page and no groups: nothing wants the dots whatever the width, the one action may leave
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AiPage = null }, map: app => app.MapPages(t => t == typeof(LeavingKeysPage), typeof(ClassOrderTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");

        var answer = await kit.Client.SendAsync(kit.Get("/probe-leaves", person.Token), TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("class=\"btn ghost icon-only head-more rest-fit kw-", await StartAppKit.Html(answer));
    }
}
