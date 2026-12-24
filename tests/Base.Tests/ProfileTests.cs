using System.Net;
using System.Text.RegularExpressions;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Base.Tests;

/// <summary>The bell and the profile popover, the page of all actions, the forms that save at once and the question before an edit is left (decision 877).</summary>
public class ProfileTests
{
    private static async Task<(StartAppKit Kit, TestPerson Member, TestPerson Other)> StartAsync(TestDb db)
    {
        var kit = await StartAppKit.StartAsync(db);
        return (kit, await kit.AddPersonAsync("Test Ann", "member", "en"), await kit.AddPersonAsync("Test Bea", "member", "en"));
    }

    private static async Task<string> Page(StartAppKit kit, string url, TestPerson who) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, who.Token)));

    private static string Popover(string html) => Regex.Match(html, """<div class="menu prof-pop".*?<form method="post" action="/sign-out".*?</form></div>""", RegexOptions.Singleline).Value;

    [Fact]
    public async Task The_bell_is_its_own_key_and_the_picture_opens_one_popover_that_works_without_script()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann, _) = await StartAsync(db);
        await using var _ = kit;

        var html = await Page(kit, "/", ann);
        Assert.Single(Regex.Matches(html, "id=\"prof-pop\""));
        Assert.Equal(2, Regex.Matches(html, "popovertarget=\"prof-pop\"").Count);                 // the row (computer) and the picture (phone): a button, no script needed
        Assert.Equal(2, Regex.Matches(html, "href=\"/notifications\" data-profile=\"bell\"").Count);
        Assert.DoesNotContain("av-sign", html);                                                   // the number is on the bell, never a sign on the picture

        var pop = Popover(html);
        Assert.Contains("popover=\"auto\"", pop);
        foreach (var entry in new[] { "href=\"/account\"", "href=\"/activities\"", "action=\"/preferences\"", "action=\"/sign-out\"" }) Assert.Contains(entry, pop);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(pop, "href=\"/account\""));      // the head line alone leads to the account
        Assert.Matches("<a class=\"menu-item pop-me\" href=\"/account\" aria-label=\"[^\"]+, (Account|Konto)\">", pop);
        Assert.Contains("All actions", pop);
        Assert.Equal(3, Regex.Matches(pop, "type=\"radio\" name=\"scheme\"").Count);
        Assert.Matches("<form [^>]*data-autosave=", pop);
        Assert.Contains("autosave-save", pop);                                                     // the save key of a page without script
        Assert.DoesNotContain("class=\"pop-act\"", pop);                                           // nothing runs
        Assert.DoesNotContain("area-item nav-signout", await Page(kit, "/settings", ann));         // the sign-out stands in the popover only
    }

    [Fact]
    public async Task The_popover_and_the_page_of_all_actions_show_only_the_persons_own_and_those_of_everyone()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann, bea) = await StartAsync(db);
        await using var _ = kit;
        var list = kit.App.Services.GetRequiredService<ActivityList>();
        using var mine = list.Begin(ActivityScope.Of(ann.Id), "Mine running");
        mine.Report(3, 12);
        using var theirs = list.Begin(ActivityScope.Of(bea.Id), "Theirs running");
        var done = list.Begin(ActivityScope.Of(bea.Id), "Theirs finished"); done.Finish(); done.Dispose();
        var own = list.Begin(ActivityScope.Of(ann.Id), "Mine finished"); own.Finish(); own.Dispose();

        var pop = Popover(await Page(kit, "/", ann));
        Assert.Contains("Mine running", pop);
        Assert.Contains("3 of 12", pop);
        Assert.DoesNotContain("Theirs", pop);

        foreach (var url in new[] { "/activities", "/activities/tray" })
        {
            var page = await Page(kit, url, ann);
            Assert.Contains("Mine running", page);
            Assert.Contains("Mine finished", page);
            Assert.DoesNotContain("Theirs", page);
        }
        Assert.Empty(list.Unseen(ann.Id));             // seen by opening the page
        Assert.NotEmpty(list.Unseen(bea.Id));          // and only the own ones
        Assert.NotEqual(HttpStatusCode.OK, (await kit.Client.SendAsync(kit.Get("/activities", null))).StatusCode);
    }

    private static HttpRequestMessage AutoSave(HttpRequestMessage request)
    {
        request.Headers.Add("X-Base-Autosave", "1");
        return request;
    }

    [Fact]
    public async Task A_form_that_saves_at_once_is_checked_like_a_press_and_answers_an_empty_204_only_when_saved()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann, bea) = await StartAsync(db);
        await using var _ = kit;
        Task<string> Scheme() => db.ScalarAsync<string>("select value::text from user_settings where user_id = $1 and key = 'scheme'", ann.Id);

        var saved = await kit.Client.SendAsync(AutoSave(kit.Post("/settings/appearance", ann, ann.FormToken, [new("scheme", "dark"), new("lang", "en")])));
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.True(saved.Headers.Contains("X-Base-Saved"));
        Assert.False(saved.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.Contains("hint", StringComparison.OrdinalIgnoreCase)));        // no "saved" line waits for a later page
        Assert.Equal("\"dark\"", await Scheme());

        // the form token of somebody else, and none at all: refused, nothing written
        foreach (var token in new[] { bea.FormToken, "" })
        {
            var refused = await kit.Client.SendAsync(AutoSave(kit.Post("/settings/appearance", ann, token, [new("scheme", "light"), new("lang", "en")])));
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.False(refused.Headers.Contains("X-Base-Saved"));
        }
        Assert.Equal("\"dark\"", await Scheme());

        // not signed in: no 204, so the script never says "saved"
        var out_ = await kit.Client.SendAsync(AutoSave(kit.Post("/settings/appearance", null, ann.FormToken, [new("scheme", "light")])));
        Assert.NotEqual(HttpStatusCode.NoContent, out_.StatusCode);

        // a wrong value is a failure, and the other cards answer the same way
        var wrong = await kit.Client.SendAsync(AutoSave(kit.Post("/settings/notifications", ann, ann.FormToken, [new("quiet_on", "1")])));
        Assert.False(wrong.IsSuccessStatusCode);
        Assert.False(wrong.Headers.Contains("X-Base-Saved"));
        var list = await kit.Client.SendAsync(AutoSave(kit.Post("/settings/list", ann, ann.FormToken, [new("hideDone", "1")])));
        Assert.Equal(HttpStatusCode.NoContent, list.StatusCode);

        // without the header the same post works as ever (a page without script)
        var plain = await kit.Client.SendAsync(kit.Post("/settings/appearance", ann, ann.FormToken, [new("scheme", "light"), new("lang", "en")]));
        Assert.Equal(HttpStatusCode.SeeOther, plain.StatusCode);
    }

    [Fact]
    public async Task The_cards_that_save_at_once_have_no_save_button_of_their_own_and_an_edit_form_asks_before_it_is_left()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann, _) = await StartAsync(db);
        await using var _ = kit;

        foreach (var url in new[] { "/settings/appearance", "/settings/notifications", "/settings/list" })
        {
            var page = await Page(kit, url, ann);
            var main = Regex.Match(page, "<main.*?</main>", RegexOptions.Singleline).Value;
            Assert.Matches("<form [^>]*data-autosave=", main);                                    // on the form itself, not on a field of it
            Assert.Contains("data-autosave-failed", main);
            Assert.DoesNotContain("class=\"form-actions\"", main);                                  // the only save button is the no-script one
        }
        var edit = await Page(kit, "/items/new", ann);
        Assert.Matches("<form [^>]*data-guard=\"\"", edit);
        Assert.Contains("<template data-discard=\"\">", edit);
        Assert.Contains("Discard changes?", edit);
    }

    [Fact]
    public async Task The_scripts_that_save_and_guard_decide_in_pure_functions()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-guard-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "LeaveGuard.mjs"), Repo.Read("src", "Base.Ui", "Components", "LeaveGuard", "LeaveGuard.js").Replace("'./dom.js'", "'./dom.mjs'"));
            File.WriteAllText(Path.Combine(dir.FullName, "AutoSave.mjs"), Repo.Read("src", "Base.Ui", "Components", "AutoSave", "AutoSave.js").Replace("'./dom.js'", "'./dom.mjs'"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "dom.js"), Path.Combine(dir.FullName, "dom.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "leave-guard.test.mjs"), Path.Combine(dir.FullName, "leave-guard.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "leave-guard.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
