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

    [Page("/probe-step", Permissions.Session)]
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
        map: app => app.MapPages(t => t == typeof(StepProbePage), typeof(StepUpTypedValuesTests).Assembly));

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
        Assert.DoesNotContain("ABCD-EFGH", back.Html);                                // a field named like a secret is not kept either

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
    public void The_memory_keeps_nothing_that_may_be_secret_and_is_bounded()
    {
        foreach (var name in new[] { "password", "new_password", "proof", "api_key", "apikey", "TOKEN", "secret", "totp", "code", "_token", "pin", "credential" })
            Assert.True(StepUpMemory.IsSecret(name), name);
        foreach (var name in new[] { "name", "title", "host", "note", "description", "domain" })
            Assert.False(StepUpMemory.IsSecret(name), name);

        var memory = new StepUpMemory(new ManualTime(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)));
        var form = new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["name"] = "x", ["password"] = "p", ["long"] = new string('a', StepUpMemory.MaxLength + 1), ["two"] = new[] { "a", "b" } });
        var session = Guid.NewGuid();
        memory.Keep(session, "/p", form);
        var taken = memory.Take(session, "/p")!;
        Assert.Equal("x", taken.Get("name"));
        Assert.Equal("", taken.Get("password"));
        Assert.Equal("", taken.Get("long"));
        Assert.Equal("", taken.Get("two"));
        Assert.Null(memory.Take(session, "/p"));
        // a cap on the whole memory: live entries are never thrown out for new ones, the new one is simply not kept
        for (var i = 0; i < StepUpMemory.MaxEntries + 50; i++) memory.Keep(Guid.NewGuid(), "/p", form);
        Assert.Equal(StepUpMemory.MaxEntries, memory.Count);
    }
}
