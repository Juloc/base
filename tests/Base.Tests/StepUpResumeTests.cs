using System.Net;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>
/// A post that needs a fresh proof is resumed after it (AUTH-15): one press is enough. The server keeps the post for the session, the confirm page proves, and the server runs the same page's <c>Post</c> again with the kept form. These tests drive real
/// forms without script through a probe page and through the connections page; the kept post is bound to the session, used once, short-lived, and a secret in it is nowhere but the memory of the process.
/// </summary>
public class StepUpResumeTests
{
    public sealed record StepIn(string Name);

    public sealed class ResumeStep : Service<StepIn, None>
    {
        public readonly List<string> Ran = [];
        public override ServiceInfo Info => new(Op.Execute, Permissions.Session) { StepUp = "test.step" };
        protected override ValueTask<Result<None>> Run(Call<StepIn> c) { lock (Ran) Ran.Add(c.In.Name); return ValueTask.FromResult<Result<None>>(new None()); }
    }

    /// <summary>What the probe page saw in its post: the route, the query, the fields.</summary>
    public static readonly List<string> Seen = [];

    [Page("/resume-probe/{id:guid}", Permissions.Session)]
    public sealed class ResumeProbePage(ResumeStep step) : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

        public override async ValueTask<PageResult> Post(PageContext c, FormData form)
        {
            var r = await c.Run(step, new StepIn(form.Get("name") + "|" + form.Get("secret")));
            if (!r.Ok) return PageResult.Again(r.Error!);
            lock (Seen) Seen.Add($"{c.Route("id")} q={c.QueryOnce("q")} here={c.Here} name={form.Get("name")} secret={form.Get("secret")} token={form.Get("_token").Length} req={c.Request.Path}{c.Request.QueryString}|{c.Request.Query["q"]}|{c.Request.Form["name"]}|{c.Request.RouteValues["id"]}");
            return PageResult.Redirect(c.Here, "settings.saved");
        }

        public override void Define(PageBody page) { page.Title("settings.title"); page.Add(new Form("/resume-probe/x", new FormControl("name", "settings.title", Form), new Button("settings.title"))); }
    }

    [Page("/resume-probe-off", Permissions.Session, ResumeOnStepUp = false)]
    public sealed class NoResumePage(ResumeStep step) : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override async ValueTask<PageResult> Post(PageContext c, FormData form) { var r = await c.Run(step, new StepIn(form.Get("name"))); return r.Ok ? PageResult.Redirect("/resume-probe-off", "settings.saved") : PageResult.Again(r.Error!); }
        public override void Define(PageBody page) { page.Title("settings.title"); page.Add(new Form("/resume-probe-off", new FormControl("name", "settings.title", Form), new Button("settings.title"))); }
    }

    private const string Secret = "tok-SECRET-1234-resume";
    private static readonly string Id = "3f2c6c0e-0a40-4c7a-9a10-5d1c2b1a7e11";

    private sealed class World : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required RealPerson Admin;
        public required ResumeStep Step;

        public static async Task<World> CreateAsync()
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var step = new ResumeStep();
            var kit = await StartAppKit.StartAsync(db,
                configure: b => { b.Services.AddSingleton(step); b.Services.AddSingleton<IService>(step); },
                map: app => app.MapPages(t => t == typeof(ResumeProbePage) || t == typeof(NoResumePage), typeof(StepUpResumeTests).Assembly));
            var w = new World { Db = db, Kit = kit, Admin = await kit.AddRealPersonAsync("root", "admin"), Step = step };
            await w.StaleAsync();
            lock (Seen) Seen.Clear();
            return w;
        }

        public Task StaleAsync() => Db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", Admin.Id);

        public string Url => $"/resume-probe/{Id}?q=7";

        /// <summary>The post of the probe page, as its form sends it, with a secret in it; refused for want of a proof.</summary>
        public Task<(HttpResponseMessage Response, string Html)> PostAsync(TestPerson? who = null) =>
            Kit.SendFormAsync(Url, who ?? Admin.Who, ("name", "Ada"), ("secret", Secret));

        /// <summary>The confirm page's own form with the right password and the id of the kept post.</summary>
        public Task<(HttpResponseMessage Response, string Html)> ConfirmAsync(string? resume, TestPerson? who = null, string proof = TestAccounts.Password, string? next = null)
        {
            (string, string)[] fields = [("proof", proof), ("purpose", "test.step"), ("next", next ?? Url), .. resume is null ? Array.Empty<(string, string)>() : [("resume", resume)]];
            return Kit.SendFormAsync("/confirm", who ?? Admin.Who, fields);
        }

        public async ValueTask DisposeAsync() { await Kit.DisposeAsync(); await Db.DisposeAsync(); }
    }

    [Fact]
    public async Task One_press_is_enough_a_post_a_step_up_a_proof_and_the_change_is_done()
    {
        await using var w = await World.CreateAsync();
        var posted = await w.PostAsync();
        Assert.Equal(HttpStatusCode.SeeOther, posted.Response.StatusCode);
        var resume = StartAppKit.ResumeId(posted.Response);
        Assert.NotNull(resume);
        Assert.StartsWith("/confirm?purpose=test.step&next=" + Uri.EscapeDataString(w.Url) + "&resume=", StartAppKit.Location(posted.Response));
        Assert.Empty(w.Step.Ran);                                                                   // nothing ran without the proof
        Assert.DoesNotContain(Secret, StartAppKit.Location(posted.Response));                       // never in the address

        // the confirm page (no script: a plain form) carries the id; the person types the password and presses once
        var (page, html) = await w.Kit.VisitAsync(StartAppKit.Location(posted.Response), w.Admin.Who);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains($"name=\"resume\" value=\"{resume}\"", html);
        Assert.DoesNotContain(Secret, html);
        Assert.Contains("action=\"/confirm\"", html);                           // a plain form: the whole round trip here is forms and redirects, no script runs in this test (PAGE-01)
        var done = await w.ConfirmAsync(resume);

        // the answer is the post's own: its redirect (to the page it was posted to, query and all) and its hint, not "confirmed"
        Assert.Equal(HttpStatusCode.SeeOther, done.Response.StatusCode);
        Assert.Equal(w.Url, StartAppKit.Location(done.Response));
        Assert.Equal("settings.saved", StartAppKit.SetCookie(done.Response, "startapp_hint").Value);
        Assert.Equal([$"Ada|{Secret}"], w.Step.Ran);
        // the page saw its route, its query and its fields as they were posted, and no token field (the token is the session's, checked again by the pipeline)
        Assert.Equal([$"{Id} q=7 here={w.Url} name=Ada secret={Secret} token=0 req=/resume-probe/{Id}?q=7|7|Ada|{Id}"], Seen.ToArray());          // and c.Request itself shows the ORIGINAL request, not the confirm page's (L4)
    }

    [Fact]
    public async Task The_resume_is_used_once_and_a_second_use_says_to_press_again()
    {
        await using var w = await World.CreateAsync();
        var resume = StartAppKit.ResumeId((await w.PostAsync()).Response)!;
        Assert.Equal(w.Url, StartAppKit.Location((await w.ConfirmAsync(resume)).Response));
        Assert.Single(w.Step.Ran);

        // the same id again (the back button and a second press): nothing runs a second time, and the person is told
        var again = await w.ConfirmAsync(resume);
        Assert.Equal(HttpStatusCode.SeeOther, again.Response.StatusCode);
        Assert.Equal(w.Url, StartAppKit.Location(again.Response));
        Assert.Equal("stepup.resume_lost", StartAppKit.SetCookie(again.Response, "startapp_hint").Value);
        Assert.Single(w.Step.Ran);
    }

    [Fact]
    public async Task An_id_of_another_session_does_nothing_and_does_not_use_the_post_up()
    {
        await using var w = await World.CreateAsync();
        var phone = await w.Kit.AddDeviceAsync(w.Admin.Id);                                          // the same person on another device: another session
        var resume = StartAppKit.ResumeId((await w.PostAsync()).Response)!;

        // the other session proves with the right password and passes the id: it gets the hint, and nothing runs
        var foreign = await w.ConfirmAsync(resume, phone);
        Assert.Equal("stepup.resume_lost", StartAppKit.SetCookie(foreign.Response, "startapp_hint").Value);
        Assert.Empty(w.Step.Ran);
        // the page of the other session does not even admit that the id exists
        var shown = await w.Kit.VisitAsync($"/confirm?purpose=test.step&next=%2F&resume={resume}", phone);
        Assert.DoesNotContain($"value=\"{resume}\"", shown.Html);
        Assert.Contains("Please press the button again.", StartAppKit.Plain(shown.Html));
        // the session it belongs to still has it
        await w.StaleAsync();
        Assert.Equal("settings.saved", StartAppKit.SetCookie((await w.ConfirmAsync(resume)).Response, "startapp_hint").Value);
        Assert.Single(w.Step.Ran);
        // ids that are not ids are not looked up at all
        foreach (var junk in new[] { "x", new string('A', 22) + "A", "../../etc/passwd", "AAAAAAAAAAAAAAAAAAAAAA" })
            Assert.Equal("stepup.resume_lost", StartAppKit.SetCookie((await w.ConfirmAsync(junk)).Response, "startapp_hint").Value);
        Assert.Single(w.Step.Ran);
    }

    [Fact]
    public async Task The_kept_post_expires_after_two_minutes()
    {
        await using var w = await World.CreateAsync();
        var resume = StartAppKit.ResumeId((await w.PostAsync()).Response)!;
        w.Kit.Accounts.Clock.Advance(ResumeMemory.Life - TimeSpan.FromSeconds(1));
        Assert.Contains("name=\"resume\"", (await w.Kit.VisitAsync($"/confirm?purpose=test.step&next=%2F&resume={resume}", w.Admin.Who)).Html);       // two minutes: still kept a second before
        w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(2));
        // the page says it before the person types anything, and the post is gone for good
        var shown = await w.Kit.VisitAsync($"/confirm?purpose=test.step&next=%2F&resume={resume}", w.Admin.Who);
        Assert.Contains("Please press the button again.", StartAppKit.Plain(shown.Html));
        var late = await w.ConfirmAsync(resume);
        Assert.Equal("stepup.resume_lost", StartAppKit.SetCookie(late.Response, "startapp_hint").Value);
        Assert.Empty(w.Step.Ran);
        Assert.Empty(Seen);
    }

    [Fact]
    public async Task A_secret_field_is_not_in_the_database_the_log_a_page_or_an_address()
    {
        await using var w = await World.CreateAsync();
        var posted = await w.PostAsync();
        var resume = StartAppKit.ResumeId(posted.Response)!;
        var confirmPage = await w.Kit.VisitAsync(StartAppKit.Location(posted.Response), w.Admin.Who);
        var wrong = await w.ConfirmAsync(resume, proof: "not the password");                         // a wrong proof shows the form again, still without the kept post
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.Response.StatusCode);
        Assert.Contains($"name=\"resume\" value=\"{resume}\"", wrong.Html);                         // and keeps the id for the next try
        var done = await w.ConfirmAsync(resume);

        foreach (var text in new[] { posted.Html, confirmPage.Html, wrong.Html, done.Html, StartAppKit.Location(posted.Response), StartAppKit.Location(done.Response), string.Join(" ", done.Response.Headers.Select(h => h.Key + string.Join("", h.Value))) })
            Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain(Secret, w.Kit.Logs.All);
        // not in any table (every text of every column of the whole database, as a row's text)
        foreach (var table in await w.Db.Data.QueryAsync("select tablename from pg_tables where schemaname = 'public'", r => r.GetString(0), TestContext.Current.CancellationToken))
            Assert.Equal(0, await w.Db.ScalarAsync<long>($"select count(*) from \"{table}\" where \"{table}\"::text like $1", "%" + Secret + "%"));
        // (the secret did reach the page that the person's own press reaches: it is what the post carried)
        Assert.Equal(Secret, Seen.Single().Split("secret=")[1].Split(' ')[0]);
    }

    [Fact]
    public async Task A_lost_post_shows_a_hint_with_a_way_back_never_nothing()
    {
        await using var w = await World.CreateAsync();
        // an id nobody has (a server that started again): the confirm page says so, and still asks for the proof; the way back stays
        var ghost = "AAAAAAAAAAAAAAAAAAAAAA";
        var asked = await w.Kit.VisitAsync($"/confirm?purpose=test.step&next={Uri.EscapeDataString(w.Url)}&resume={ghost}", w.Admin.Who);
        Assert.Equal(HttpStatusCode.OK, asked.Response.StatusCode);
        Assert.Contains("What you started is not kept any more. Please press the button again.", StartAppKit.Plain(asked.Html));
        Assert.DoesNotContain("name=\"resume\"", asked.Html);
        Assert.Contains($"href=\"{w.Url}\"", asked.Html);
        // proving without a kept post goes back to the page as it always did
        var back = await w.ConfirmAsync(null);
        Assert.Equal(w.Url, StartAppKit.Location(back.Response));
        Assert.Equal("stepup.done", StartAppKit.SetCookie(back.Response, "startapp_hint").Value);
        // confirmed already and the post is gone: not a silent redirect, the page says so and links back
        var fresh = await w.Kit.VisitAsync($"/confirm?purpose=test.step&next={Uri.EscapeDataString(w.Url)}&resume={ghost}", w.Admin.Who);
        Assert.Equal(HttpStatusCode.OK, fresh.Response.StatusCode);
        Assert.Contains("Please press the button again.", StartAppKit.Plain(fresh.Html));
        Assert.Contains($"href=\"{w.Url}\"", fresh.Html);
        // confirmed already and the post is kept (another tab proved): the page offers to continue, and continuing runs it without a second proof
        await w.StaleAsync();
        var resume = StartAppKit.ResumeId((await w.PostAsync()).Response)!;
        await w.Kit.ConfirmedAsync(w.Admin.Who);
        var offered = await w.Kit.VisitAsync($"/confirm?purpose=test.step&next={Uri.EscapeDataString(w.Url)}&resume={resume}", w.Admin.Who);
        Assert.Equal(HttpStatusCode.OK, offered.Response.StatusCode);
        Assert.Contains("Continue", StartAppKit.Plain(offered.Html));
        Assert.Empty(w.Step.Ran);
        var go = await w.ConfirmAsync(resume, proof: "");
        Assert.Equal(w.Url, StartAppKit.Location(go.Response));
        Assert.Single(w.Step.Ran);
    }

    [Fact]
    public async Task A_page_that_opts_out_is_not_resumed_and_the_person_presses_again_as_before()
    {
        await using var w = await World.CreateAsync();
        var posted = await w.Kit.SendFormAsync("/resume-probe-off", w.Admin.Who, ("name", "Ada"));
        Assert.Equal("/confirm?purpose=test.step&next=%2Fresume-probe-off", StartAppKit.Location(posted.Response));
        Assert.Null(StartAppKit.ResumeId(posted.Response));
    }

    [Fact]
    public async Task Only_the_confirm_page_may_ask_for_a_resume_and_a_post_to_the_probe_cannot_make_one_up()
    {
        await using var w = await World.CreateAsync();
        var resume = StartAppKit.ResumeId((await w.PostAsync()).Response)!;
        // a form posted to ANOTHER page with a resume field does nothing special: the field is just a field
        await w.Kit.ConfirmedAsync(w.Admin.Who);
        var other = await w.Kit.SendFormAsync("/resume-probe-off", w.Admin.Who, ("name", "Bob"), ("resume", resume));
        Assert.Equal("/resume-probe-off", StartAppKit.Location(other.Response));
        Assert.Equal(["Bob"], w.Step.Ran);                                                          // only its own post ran; the kept one waits
        Assert.Empty(Seen);
    }

    [Fact]
    public async Task Cancel_on_the_confirm_page_drops_the_kept_post_so_the_back_button_cannot_bring_it_back()
    {
        await using var w = await World.CreateAsync();
        var posted = await w.PostAsync();
        var resume = StartAppKit.ResumeId(posted.Response)!;
        var page = await w.Kit.VisitAsync(StartAppKit.Location(posted.Response), w.Admin.Who);
        Assert.Contains("confirm-cancel-form", page.Html);                                          // a Cancel that is a post, so a visit changes nothing
        var cancelled = await w.Kit.SendFormAsync("/confirm", w.Admin.Who, ("next", w.Url), ("resume", resume), ("cancel", "1"));
        Assert.Equal(HttpStatusCode.SeeOther, cancelled.Response.StatusCode);
        Assert.Equal(w.Url, StartAppKit.Location(cancelled.Response));
        Assert.Null(StartAppKit.SetCookie(cancelled.Response, "startapp_hint").Value);
        // the back button and the password: nothing runs, the person is told
        var back = await w.ConfirmAsync(resume);
        Assert.Equal("stepup.resume_lost", StartAppKit.SetCookie(back.Response, "startapp_hint").Value);
        Assert.Empty(w.Step.Ran);
        // another session's Cancel drops nothing
        var again = StartAppKit.ResumeId((await w.PostAsync()).Response)!;
        var phone = await w.Kit.AddDeviceAsync(w.Admin.Id);
        await w.Kit.SendFormAsync("/confirm", phone, ("next", w.Url), ("resume", again), ("cancel", "1"));
        Assert.Equal(w.Url, StartAppKit.Location((await w.ConfirmAsync(again)).Response));
        Assert.Single(w.Step.Ran);
    }

    [Fact]
    public void Marking_a_request_as_confirmed_is_not_public()
    {
        Assert.Null(typeof(RequestScope).GetMethod("MarkConfirmed", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance));
        Assert.NotNull(typeof(RequestScope).GetMethod("MarkConfirmed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance));
    }

    [Fact]
    public void The_memory_is_bounded_per_session_and_overall_and_a_foreign_id_uses_nothing_up()
    {
        var clock = new ManualTime(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        var memory = new ResumeMemory(clock);
        ResumedPost Make(Guid session) => new()
        {
            Session = session, Runner = null!, Path = "/p", Query = "", Route = new Dictionary<string, string>(), Fields = new Dictionary<string, StringValues> { ["a"] = "b" }, Until = memory.UntilFromNow(),
        };
        var me = Guid.NewGuid();
        var ids = Enumerable.Range(0, ResumeMemory.MaxPerSession + 2).Select(_ => memory.Keep(Make(me))!).ToList();
        // ids are 22 characters of base64url (128 bits) and never repeat
        Assert.All(ids, id => Assert.True(ResumeMemory.IsId(id)));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        // three per session: the oldest of this session went
        Assert.False(memory.Exists(me, ids[0]));
        Assert.False(memory.Exists(me, ids[1]));
        Assert.True(memory.Exists(me, ids[^1]));
        Assert.Equal(ResumeMemory.MaxPerSession, memory.Count);
        // a foreign session neither sees nor takes it, and it is still there for its owner, once
        Assert.False(memory.Exists(Guid.NewGuid(), ids[^1]));
        Assert.Null(memory.Take(Guid.NewGuid(), ids[^1]));
        Assert.NotNull(memory.Take(me, ids[^1]));
        Assert.Null(memory.Take(me, ids[^1]));
        // old ones are gone
        var old = memory.Keep(Make(me))!;
        clock.Advance(ResumeMemory.Life + TimeSpan.FromSeconds(1));
        Assert.False(memory.Exists(me, old));
        Assert.Null(memory.Take(me, old));
        // the whole memory is capped and never refuses (M2): when it is full the OLDEST entry goes, so another person's post is kept and the first of all is the one lost
        var firstSession = Guid.NewGuid();
        var first = memory.Keep(Make(firstSession));
        var owners = new List<(Guid Session, string Id)>();
        for (var i = 0; i < ResumeMemory.MaxEntries - 1; i++) { var who = Guid.NewGuid(); owners.Add((who, memory.Keep(Make(who)))); }
        Assert.Equal(ResumeMemory.MaxEntries, memory.Count);
        var newest = Guid.NewGuid();
        var kept = memory.Keep(Make(newest));
        Assert.NotNull(kept);
        Assert.Equal(ResumeMemory.MaxEntries, memory.Count);
        Assert.True(memory.Exists(newest, kept));
        Assert.False(memory.Exists(firstSession, first));                                           // the oldest of all was the one that went
        Assert.True(memory.Exists(owners[^1].Session, owners[^1].Id));
        Assert.True(memory.Exists(owners[0].Session, owners[0].Id));
        // a session that has the most it may loses its own oldest, even when the memory is full
        var busy = Guid.NewGuid();
        var mineIds = Enumerable.Range(0, ResumeMemory.MaxPerSession).Select(_ => memory.Keep(Make(busy))).ToList();
        var extra = memory.Keep(Make(busy));
        Assert.False(memory.Exists(busy, mineIds[0]));
        Assert.True(memory.Exists(busy, extra));
        Assert.True(memory.Exists(busy, mineIds[^1]));
        // expired entries go on EVERY keep, not only when the memory is full
        clock.Advance(ResumeMemory.Life + TimeSpan.FromSeconds(1));
        memory.Keep(Make(Guid.NewGuid()));
        Assert.Equal(1, memory.Count);
        // the life is two minutes, and Drop (a Cancel) takes a post away for its own session only
        Assert.Equal(TimeSpan.FromMinutes(2), ResumeMemory.Life);
        var dropped = memory.Keep(Make(me));
        memory.Drop(Guid.NewGuid(), dropped);
        Assert.True(memory.Exists(me, dropped));
        memory.Drop(me, dropped);
        Assert.False(memory.Exists(me, dropped));
        Assert.Equal("ResumedPost", Make(me).ToString());                                           // a log line of it says nothing
    }
}
