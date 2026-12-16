using System.Net;
using Base.Core;
using Base.Web;

namespace Base.Tests;

/// <summary>
/// The guided setup (decision 792): the pure logic (next step, count, finished, skip, unknown stored keys), the check of the declaration at the start, and the pages on the start app: administrators only, the form token, skip and the end page, the banner and its hiding. Throwaway values only.
/// </summary>
public class GuidedSetupTests
{
    private static SetupStep Step(string key, bool maySkip = true, string link = "/x") => new(key, new Localized("Step " + key, "Schritt " + key), null, link, maySkip, _ => ValueTask.FromResult(false));

    private static IReadOnlySet<string> Done(params string[] keys) => new HashSet<string>(keys);

    [Fact]
    public void The_next_step_is_the_first_that_is_neither_done_nor_skipped_and_the_count_and_the_end_follow()
    {
        SetupStep[] steps = [Step("a"), Step("b"), Step("c", maySkip: false)];
        var none = SetupState.None;
        Assert.Equal("a", SetupPlan.Next(steps, Done(), none)!.Key);
        Assert.Equal("b", SetupPlan.Next(steps, Done("a"), none)!.Key);
        var skipped = new SetupState(true, false, ["b"]);
        Assert.Equal("c", SetupPlan.Next(steps, Done("a"), skipped)!.Key);
        Assert.Equal(1, SetupPlan.DoneCount(steps, Done("a")));           // a skipped step is not done
        Assert.False(SetupPlan.Finished(steps, Done("a"), skipped));
        Assert.True(SetupPlan.Finished(steps, Done("a", "c"), skipped));
        Assert.Equal(["b"], SetupPlan.SkippedOpen(steps, Done("a", "c"), skipped).Select(s => s.Key));
        // resume: the open step first, else the first one put off, else nothing
        Assert.Equal("c", SetupPlan.Resume(steps, Done("a"), skipped)!.Key);
        Assert.Equal("b", SetupPlan.Resume(steps, Done("a", "c"), skipped)!.Key);
        Assert.Null(SetupPlan.Resume(steps, Done("a", "b", "c"), skipped));
        // a step put off that is done in the meantime is not listed as put off
        Assert.Empty(SetupPlan.SkippedOpen(steps, Done("a", "b", "c"), skipped));
    }

    [Fact]
    public void A_step_that_may_not_be_skipped_is_refused_and_a_skip_is_kept_once()
    {
        SetupStep[] steps = [Step("a"), Step("b", maySkip: false)];
        Assert.Null(SetupPlan.Skip(steps, SetupState.None, "b"));
        Assert.Null(SetupPlan.Skip(steps, SetupState.None, "nope"));
        var once = SetupPlan.Skip(steps, SetupState.None, "a")!;
        Assert.Equal(["a"], once.Skipped);
        Assert.True(once.Started);
        Assert.Equal(["a"], SetupPlan.Skip(steps, once, "a")!.Skipped);
    }

    [Fact]
    public void Unknown_keys_and_unskippable_steps_in_the_stored_state_are_ignored_and_a_broken_state_is_not_started()
    {
        SetupStep[] steps = [Step("a"), Step("b", maySkip: false)];
        var state = SetupPlan.Parse("""{"started":true,"dismissed":true,"skipped":["a","gone","b",7,"a"]}""", steps);
        Assert.True(state.Started);
        Assert.True(state.Dismissed);
        Assert.Equal(["a"], state.Skipped);
        foreach (var broken in new[] { null, "not json", "[1]", "" })
            Assert.False(SetupPlan.Parse(broken, steps).Started);
        Assert.Equal(SetupPlan.ToJson(state), SetupPlan.ToJson(SetupPlan.Parse(SetupPlan.ToJson(state), steps)));
    }

    [Fact]
    public void A_wrong_declaration_is_named_at_the_start()
    {
        SetupPlan.Check([Step("one"), Step("two-2", link: "/people/new")]);
        Assert.Contains("at least one", Assert.Throws<InvalidOperationException>(() => SetupPlan.Check([])).Message);
        Assert.Contains("used twice", Assert.Throws<InvalidOperationException>(() => SetupPlan.Check([Step("one"), Step("one")])).Message);
        foreach (var key in new[] { "", "Upper", "with space", "under_score", "-dash" })
            Assert.Contains("lower-case", Assert.Throws<InvalidOperationException>(() => SetupPlan.Check([Step(key)])).Message);
        foreach (var link in new[] { "people", "//example.com/x", "https://example.com/", "/a\\b" })
            Assert.Contains("Link", Assert.Throws<InvalidOperationException>(() => SetupPlan.Check([Step("one", link: link)])).Message);
    }

    [Fact]
    public async Task An_app_with_a_duplicate_key_does_not_start()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(async () => { await using var kit = await StartAppKit.StartAsync(db, options: o => o with { Setup = [Step("same"), Step("same")] }); });
        Assert.Contains("used twice", e.Message);
    }

    private sealed class Flags { public volatile bool AlphaDone; }

    private static async Task<(StartAppKit Kit, Flags Flags, TestPerson Admin, TestPerson Member)> StartAsync(TestDb db)
    {
        var flags = new Flags();
        var kit = await StartAppKit.StartAsync(db, options: o => o with
        {
            Setup =
            [
                new("alpha", new Localized("Alpha job", "Alpha-Aufgabe"), new Localized("Do the alpha job."), "/settings", false, _ => ValueTask.FromResult(flags.AlphaDone)),
                new("beta", new Localized("Beta job", "Beta-Aufgabe"), null, "/people", true, _ => ValueTask.FromResult(false)),
            ],
        });
        return (kit, flags, await kit.AddPersonAsync("root", "admin"), await kit.AddPersonAsync("mia", "member"));
    }

    [Fact]
    public async Task Only_an_administrator_has_the_setup_page_and_the_banner_and_a_post_needs_the_form_token()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, _, admin, member) = await StartAsync(db);
        await using var _ = kit;

        Assert.Equal(HttpStatusCode.Forbidden, (await kit.VisitAsync("/setup/steps", member)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kit.SendFormAsync("/setup/steps", member, ("do", "dismiss"))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.VisitAsync("/setup/steps", null)).Response.StatusCode);
        // a post without the token is refused, from an administrator too, and changes nothing
        var noToken = await kit.Client.SendAsync(kit.Post("/setup/steps", admin, null, [new("do", "skip"), new("key", "beta")]), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, noToken.StatusCode);

        // the administrator is sent to the setup once, from the home; the member never
        var home = await kit.VisitAsync("/", admin);
        Assert.Equal(HttpStatusCode.SeeOther, home.Response.StatusCode);
        Assert.Equal("/setup/steps", StartAppKit.Location(home.Response));
        var again = await kit.VisitAsync("/", admin);
        Assert.Equal(HttpStatusCode.OK, again.Response.StatusCode);
        Assert.Contains("Setup: 0 of 2 done", StartAppKit.Plain(again.Html));
        var memberHome = await kit.VisitAsync("/", member);
        Assert.Equal(HttpStatusCode.OK, memberHome.Response.StatusCode);
        Assert.DoesNotContain("Setup: ", StartAppKit.Plain(memberHome.Html));
        // never on the setup page itself
        Assert.DoesNotContain("Setup: ", StartAppKit.Plain((await kit.VisitAsync("/setup/steps", admin)).Html));
    }

    [Fact]
    public async Task Done_is_asked_again_a_step_that_must_be_done_cannot_be_skipped_and_a_skip_shows_on_the_end_page_and_the_banner_goes_after_hiding()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, flags, admin, _) = await StartAsync(db);
        await using var _ = kit;

        var first = await kit.VisitAsync("/setup/steps", admin);
        var text = StartAppKit.Plain(first.Html);
        Assert.Contains("Alpha job", text);
        Assert.Contains("Step 1 of 2", text);
        Assert.DoesNotContain("value=\"skip\"", first.Html);                        // the first step must be done
        Assert.Contains("href=\"/settings\"", first.Html);

        // a skip of a step that may not be skipped is refused
        Assert.NotEqual(HttpStatusCode.SeeOther, (await kit.SendFormAsync("/setup/steps", admin, ("do", "skip"), ("key", "alpha"))).Response.StatusCode);
        // "Done, next" while the check says no: back to the step
        var notYet = await kit.SendFormAsync("/setup/steps", admin, ("do", "done"), ("key", "alpha"));
        Assert.Equal("/setup/steps?step=alpha", StartAppKit.Location(notYet.Response));
        flags.AlphaDone = true;
        var banner = await kit.VisitAsync("/", admin);
        Assert.Contains("Setup: 1 of 2 done", StartAppKit.Plain(banner.Html));
        Assert.Equal("/setup/steps", StartAppKit.Location((await kit.SendFormAsync("/setup/steps", admin, ("do", "done"), ("key", "alpha"))).Response));

        var second = await kit.VisitAsync("/setup/steps", admin);
        Assert.Contains("Beta job", StartAppKit.Plain(second.Html));
        Assert.Contains("value=\"skip\"", second.Html);
        Assert.Equal("/setup/steps", StartAppKit.Location((await kit.SendFormAsync("/setup/steps", admin, ("do", "skip"), ("key", "beta"))).Response));

        var end = await kit.VisitAsync("/setup/steps", admin);
        var endText = StartAppKit.Plain(end.Html);
        Assert.Contains("All set", endText);
        Assert.Contains("Beta job", endText);
        Assert.DoesNotContain("Alpha job", endText);
        Assert.Contains("href=\"/setup/steps?step=beta\"", end.Html);
        Assert.Contains("href=\"/people\"", end.Html);
        // finished (done or skipped): no banner; ?step= opens the step again
        Assert.DoesNotContain("Setup: ", StartAppKit.Plain((await kit.VisitAsync("/", admin)).Html));
        Assert.Contains("Beta job", StartAppKit.Plain((await kit.VisitAsync("/setup/steps?step=beta", admin)).Html));
        Assert.Equal(HttpStatusCode.NotFound, (await kit.VisitAsync("/setup/steps?step=nope", admin)).Response.StatusCode);
    }

    [Fact]
    public async Task Hiding_the_banner_sets_dismissed_and_the_banner_stays_gone()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, _, admin, _) = await StartAsync(db);
        await using var _ = kit;
        await kit.VisitAsync("/", admin);
        var shown = await kit.VisitAsync("/", admin);
        Assert.Contains("Setup: 0 of 2 done", StartAppKit.Plain(shown.Html));
        var hide = await kit.SendFormAsync("/setup/steps", admin, ("do", "dismiss"), ("back", "/"));
        Assert.Equal(HttpStatusCode.SeeOther, hide.Response.StatusCode);
        Assert.Equal("/", StartAppKit.Location(hide.Response));
        Assert.DoesNotContain("Setup: ", StartAppKit.Plain((await kit.VisitAsync("/", admin)).Html));
        // an address that is no path of this server falls back to the home
        var away = await kit.SendFormAsync("/setup/steps", admin, ("do", "dismiss"), ("back", "https://example.com/"));
        Assert.Equal("/", StartAppKit.Location(away.Response));
    }
}
