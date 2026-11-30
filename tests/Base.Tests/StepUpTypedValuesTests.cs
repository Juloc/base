using System.Net;
using Base.Core;
using Base.Service;
using Base.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// What was typed before a step-up sent the person to the confirm page is still in the form when they come back, except what may be secret; it is bound to the session and the page, short-lived, and taken once.
/// </summary>
public class StepUpTypedValuesTests
{
    public sealed record StepIn(string Name);

    public sealed class StepProbe : Service<StepIn, None>
    {
        public override ServiceInfo Info => new(Op.Execute, Permissions.Session) { StepUp = "test.step" };
        protected override ValueTask<Result<None>> Run(Call<StepIn> c) => ValueTask.FromResult<Result<None>>(new None());
    }

        [Page("/probe-step-none", Permissions.Session)]
    public sealed class StepNonePage(StepProbe step) : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override async ValueTask<PageResult> Post(PageContext c, FormData form) { var r = await c.Run(step, new StepIn(form.Get("name"))); return r.Ok ? PageResult.Redirect("/probe-step-none") : PageResult.Again(r.Error!); }
        public override void Define(PageBody page) { page.Title("settings.title"); page.Add(new Form("/probe-step-none", new FormControl("name", "settings.title", Form), new Button("settings.title"))); }
    }

    [Page("/probe-step-bad", Permissions.Session, KeepOnStepUp = ["pw"])]
    public sealed class StepBadPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) { page.Title("settings.title"); page.Add(new Form("/probe-step-bad", new FormControl("pw", "settings.title", Form, ControlKind.Password), new Button("settings.title"))); }
    }

    [Page("/probe-step-hidden", Permissions.Session, KeepOnStepUp = ["h"])]
    public sealed class StepHiddenPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) { page.Title("settings.title"); page.Add(new Form("/probe-step-hidden", new HiddenField("h", "1"), new Button("settings.title"))); }
    }

[Page("/probe-step", Permissions.Session, KeepOnStepUp = ["name", "note"])]
    public sealed class StepProbePage(StepProbe step) : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

        public override async ValueTask<PageResult> Post(PageContext c, FormData form)
        {
            var r = await c.Run(step, new StepIn(form.Get("name")));
            return r.Ok ? PageResult.Redirect("/probe-step") : PageResult.Again(r.Error!);
        }

        public override void Define(PageBody page)
        {
            page.Title("settings.title");
            page.Add(new Form("/probe-step",
                new FormControl("name", "settings.title", Form),
                new FormControl("note", "settings.language", Form),
                new FormControl("api_token", "settings.accent", Form, ControlKind.Password).NoEcho(),
                new FormControl("recovery", "settings.scheme", Form),
                new Button("settings.title")));
        }
    }

    private static Task<StartAppKit> StartAsync(TestDb db) => StartAppKit.StartAsync(db,
        configure: b => { b.Services.AddSingleton<StepProbe>(); b.Services.AddSingleton<IService>(sp => sp.GetRequiredService<StepProbe>()); },
        map: app => app.MapPages(t => t == typeof(StepProbePage) || t == typeof(StepNonePage) || t == typeof(StepBadPage) || t == typeof(StepHiddenPage), typeof(StepUpTypedValuesTests).Assembly));

    [Fact]
    public async Task The_typed_values_come_back_once_to_the_same_session_and_the_secret_ones_never_are_kept()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        var device = await kit.AddDeviceAsync(member.Id);                         // the same person on another device: another session

        var posted = await kit.SendFormAsync("/probe-step", member, ("name", "Ada Lovelace"), ("note", "two words"), ("api_token", "tok-1234-secret"), ("recovery", "ABCD-EFGH"));
        Assert.Equal(HttpStatusCode.SeeOther, posted.Response.StatusCode);
        Assert.StartsWith("/confirm?purpose=test.step&next=%2Fprobe-step", StartAppKit.Location(posted.Response));
        Assert.DoesNotContain("Ada", StartAppKit.Location(posted.Response));          // never in the address

        // another session finds nothing, and does not take it away from the one it belongs to
        var other = await kit.VisitAsync("/probe-step", device);
        Assert.DoesNotContain("Ada Lovelace", other.Html);

        var back = await kit.VisitAsync("/probe-step", member);
        Assert.Equal(HttpStatusCode.OK, back.Response.StatusCode);
        Assert.Contains("value=\"Ada Lovelace\"", back.Html);
        Assert.Contains("value=\"two words\"", back.Html);
        Assert.DoesNotContain("tok-1234-secret", back.Html);
        Assert.DoesNotContain("ABCD-EFGH", back.Html);                                // a field the page did not name is not kept, whatever its name

        // taken once: the next visit is a plain, empty form
        var again = await kit.VisitAsync("/probe-step", member);
        Assert.DoesNotContain("Ada Lovelace", again.Html);
    }

    [Fact]
    public async Task What_was_typed_is_forgotten_after_ten_minutes_and_nothing_secret_is_ever_in_the_memory()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        await kit.SendFormAsync("/probe-step", member, ("name", "Ada Lovelace"));
        kit.Accounts.Clock.Advance(TimeSpan.FromMinutes(11));
        var late = await kit.VisitAsync("/probe-step", member);
        Assert.DoesNotContain("Ada Lovelace", late.Html);
    }

    [Fact]
    public async Task A_page_that_names_nothing_keeps_nothing_by_default()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        var posted = await kit.SendFormAsync("/probe-step-none", member, ("name", "Ada Lovelace"));
        Assert.Equal(HttpStatusCode.SeeOther, posted.Response.StatusCode);
        Assert.DoesNotContain("Ada Lovelace", (await kit.VisitAsync("/probe-step-none", member)).Html);
    }

    [Fact]
    public async Task A_password_a_no_echo_or_a_hidden_control_can_never_be_marked_for_keeping()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        // the page fails when it is written (500), it never shows the control
        Assert.Equal(HttpStatusCode.InternalServerError, (await kit.VisitAsync("/probe-step-bad", member)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, (await kit.VisitAsync("/probe-step-hidden", member)).Response.StatusCode);
        var state = new FormState(null, null) { Keep = new HashSet<string> { "x" } };
        Assert.Throws<InvalidOperationException>(() => new FormControl("x", "settings.title", state, ControlKind.Password));
        Assert.Throws<InvalidOperationException>(() => new FormControl("x", "settings.title", state).NoEcho());
        _ = new FormControl("y", "settings.title", state, ControlKind.Password).NoEcho();     // not named: fine
    }

    [Fact]
    public void The_memory_keeps_only_what_is_named_and_is_bounded()
    {
        var memory = new StepUpMemory(new ManualTime(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)));
        var form = new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["name"] = "x", ["password"] = "p", ["long"] = new string('a', StepUpMemory.MaxLength + 1), ["two"] = new[] { "a", "b" }, ["other"] = "o" });
        var allowed = new HashSet<string> { "name", "long", "two" };
        var session = Guid.NewGuid();
        memory.Keep(session, "/p", form, allowed);
        var taken = memory.Take(session, "/p")!;
        Assert.Equal("x", taken.Get("name"));
        Assert.Equal("", taken.Get("password"));     // not named
        Assert.Equal("", taken.Get("other"));
        Assert.Equal("", taken.Get("long"));         // named but too long
        Assert.Equal("", taken.Get("two"));          // named but not one value
        Assert.Null(memory.Take(session, "/p"));
        memory.Keep(session, "/p", form, new HashSet<string> { "password" }.Where(_ => false).ToHashSet());
        Assert.Null(memory.Take(session, "/p"));     // nothing named: nothing kept
        for (var i = 0; i < StepUpMemory.MaxEntries + 50; i++) memory.Keep(Guid.NewGuid(), "/p", form, allowed);
        Assert.Equal(StepUpMemory.MaxEntries, memory.Count);
    }
}
