using System.Net;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Npgsql;
using StartApp;

namespace Base.Tests;

/// <summary>
/// "Confirm it is you" (step 6a, AUTH-15), in the two layers. The framework: a service that declares a step-up is refused with its own code unless the session was confirmed in the last five minutes, before anything is read or written.
/// The pages: the pipeline leads the person to the confirm page and back (<c>next</c> only a path of this server), a wrong password counts and locks like a sign-in, and the hub's own way is HubPageTests.
/// </summary>
public class StepUpPageTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private sealed class Sessions(Caller? who) : ICallerReader, ISessionGate
    {
        public ValueTask<CallerRead> ReadAsync(SqlScope sql, string sessionToken, bool renew, CancellationToken ct) => ValueTask.FromResult(new CallerRead(who, null));
        public ValueTask<bool> HoldsAsync(SqlTx tx, Caller caller, CancellationToken ct) => ValueTask.FromResult(true);
        public ValueTask<bool> SpendProofAsync(SqlTx tx, Caller caller, CancellationToken ct) => ValueTask.FromResult(true);
        public ValueTask RecordPressAsync(Base.Data.SqlTx? tx, Caller caller, string? ip, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Dangerous : Service<None, string>
    {
        public int Ran;
        public override ServiceInfo Info => new(Op.Execute, "things.write") { StepUp = "things.delete" };

        protected override ValueTask<Result<string>> Run(Call<None> c) { Ran++; return ValueTask.FromResult<Result<string>>("done"); }
    }

    private static async Task<RequestScope> ScopeAsync(DateTimeOffset? confirmed)
    {
        var source = NpgsqlDataSource.Create("Host=192.0.2.1;Database=none;Username=none;Password=none;Timeout=1");       // never connected to: the refusal comes first
        var who = new Caller(Guid.NewGuid(), "member", "Test Person", "en", "auto", null, Guid.NewGuid(), "token", false, confirmed);
        var sessions = new Sessions(who);
        var scope = new RequestScope(new DataSources(source, source), sessions, sessions, new Permissions(new Dictionary<string, string[]> { ["member"] = ["things.write"] }), new ManualTime(Now));
        await scope.ResolveCallerAsync("any", TestContext.Current.CancellationToken);
        return scope;
    }

    [Fact]
    public async Task A_service_with_a_step_up_is_refused_without_a_fresh_proof_before_anything_runs_and_passes_after_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = new Dangerous();

        // never confirmed, confirmed too long ago, and a time in the future beyond the allowed difference of clocks: refused with the one code and the purpose
        foreach (var confirmed in new DateTimeOffset?[] { null, Now - TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1), Now + TimeSpan.FromMinutes(2) })
        {
            await using var scope = await ScopeAsync(confirmed);
            var refused = await scope.Run(service, default, ct);
            Assert.Equal(StepUpRule.NeededCode, refused.Error!.Code);
            Assert.Equal(ErrorKind.Forbidden, refused.Error.Kind);
            Assert.Equal("things.delete", refused.Error.Fields![StepUpRule.PurposeField]);
        }
        Assert.Equal(0, service.Ran);

        // a proof of the last five minutes (and a clock that is a little ahead) lets it pass
        foreach (var confirmed in new DateTimeOffset?[] { Now, Now - TimeSpan.FromMinutes(5), Now + TimeSpan.FromSeconds(30) })
        {
            await using var scope = await ScopeAsync(confirmed);
            Assert.Equal("done", (await scope.Run(service, default, ct)).Value);
        }
        Assert.Equal(3, service.Ran);
        // the permission comes first: a person without it is told 403, not asked to confirm
        await using var viewer = new RequestScope(new DataSources(NpgsqlDataSource.Create("Host=192.0.2.1;Database=none;Username=none;Password=none;Timeout=1"), NpgsqlDataSource.Create("Host=192.0.2.1;Database=none;Username=none;Password=none;Timeout=1")),
            new Sessions(new Caller(Guid.NewGuid(), "viewer", "Test Viewer", "en", "auto", null, Guid.NewGuid(), "token", false, null)), new Sessions(null), new Permissions(new Dictionary<string, string[]>()), new ManualTime(Now));
        await viewer.ResolveCallerAsync("any", ct);
        Assert.Equal(ErrorKind.Forbidden, (await viewer.Run(service, default, ct)).Error!.Kind);
        Assert.Equal("forbidden", (await viewer.Run(service, default, ct)).Error!.Code);
    }

    [Fact]
    public void The_rule_is_one_for_the_logic_and_the_framework()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), AccountService.StepUpWindow);
        Assert.Equal(StepUpRule.Window, AccountService.StepUpWindow);
        Assert.False(StepUpRule.IsFresh(null, Now));
        Assert.True(StepUpRule.IsFresh(Now - StepUpRule.Window, Now));
        Assert.False(StepUpRule.IsFresh(Now - StepUpRule.Window - TimeSpan.FromTicks(1), Now));
        Assert.True(StepUpRule.IsFresh(Now + StepUpRule.Skew, Now));
        Assert.False(StepUpRule.IsFresh(Now + StepUpRule.Skew + TimeSpan.FromTicks(1), Now));
    }

    private static async Task<(StartAppKit Kit, RealPerson Admin)> StartAsync(TestDb db)
    {
        var kit = await StartAppKit.StartAsync(db);
        var admin = await kit.AddRealPersonAsync("root", "admin");
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);               // not confirmed: as a session that was started long ago
        return (kit, admin);
    }

    [Fact]
    public async Task The_confirm_page_is_one_button_leads_back_and_a_forged_press_confirms_nothing()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db);
        await using var _ = kit;
        var back = "/people";
        // (no step of the base asks for a proof except the secrets of the connections, which have their own tests; here the page is reached as the pipeline leads to it)
        var confirm = $"/confirm?purpose=test.step&next={Uri.EscapeDataString(back)}";

        var (page, html) = await kit.VisitAsync(confirm, admin.Who);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var text = StartAppKit.Plain(html);
        Assert.Contains("Confirm it is you", text);
        Assert.Contains("Press the button to confirm. The confirmation then holds on this device for five minutes.", text);
        Assert.Contains("name=\"purpose\" value=\"test.step\"", html);
        Assert.Contains($"name=\"next\" value=\"{back}\"", html);
        // decision 418: the page asks for nothing to type: no password, no code, no passkey; one button
        Assert.DoesNotContain("name=\"proof\"", html);
        Assert.DoesNotContain("type=\"password\"", html);
        Assert.DoesNotContain("<b-passkey", html);
        Assert.Contains(">Confirm<", html);

        // a press without the token of the form, or from another origin, confirms nothing (SEC-04)
        var forged = new[] { new KeyValuePair<string, string>("purpose", "test.step"), new KeyValuePair<string, string>("next", back) };
        Assert.Equal(HttpStatusCode.Forbidden, (await kit.Client.SendAsync(kit.Post("/confirm", admin.Who, null, forged), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kit.Client.SendAsync(kit.Post("/confirm", admin.Who, admin.Who.FormToken, forged, origin: "https://evil.example"), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Null(await db.ScalarAsync<DateTimeOffset?>("select confirmed_at from sessions where user_id = $1", admin.Id));
        Assert.DoesNotContain("stepup.confirmed", string.Join(' ', await db.Data.QueryAsync("select event from account_audit", r => r.GetString(0), TestContext.Current.CancellationToken)));

        // the press: back to where the person came from, with a hint, the confirmation stands and the history says what it was for. A "proof" an old form might still send is not read.
        var ok = await kit.SendFormAsync("/confirm", admin.Who, ("proof", "ignored"), ("purpose", "test.step"), ("next", back));
        Assert.Equal(HttpStatusCode.SeeOther, ok.Response.StatusCode);
        Assert.Equal(back, StartAppKit.Location(ok.Response));
        Assert.Contains("stepup.confirmed test.step", string.Join(' ', await db.Data.QueryAsync("select event || ' ' || coalesce(detail, '') from account_audit", r => r.GetString(0), TestContext.Current.CancellationToken)));
        Assert.DoesNotContain("ignored", string.Join(' ', await db.Data.QueryAsync("select coalesce(detail, '') from account_audit", r => r.GetString(0), TestContext.Current.CancellationToken)));
        Assert.True(await db.ScalarAsync<bool>("select confirmed_at is not null from sessions where user_id = $1", admin.Id));
        // while the confirmation stands the confirm page leads on at once
        Assert.Equal("/people", StartAppKit.Location((await kit.VisitAsync("/confirm?next=%2Fpeople", admin.Who)).Response));
    }

    [Fact]
    public async Task Only_a_path_of_this_server_is_ever_followed_back()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db);
        await using var _ = kit;

        // a link to the confirm page with another server as the way back: the page shows, and the way back is dropped
        foreach (var next in new[] { "https://evil.example/", "//evil.example", "\\evil.example", "javascript:alert(1)", "people" })
        {
            await kit.ConfirmedAsync(admin.Who);
            await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);
            var visit = await kit.VisitAsync("/confirm?next=" + Uri.EscapeDataString(next), admin.Who);
            Assert.Equal(HttpStatusCode.OK, visit.Response.StatusCode);
            // (the person menu's forms come back to this very page, a path of this server, whose query holds what was asked: that is no way to another server)
            Assert.DoesNotMatch("name=\"next\" value=\"(https?:|//|\\\\|javascript:)", visit.Html);
            Assert.Contains("<input type=\"hidden\" name=\"next\" value=\"/\"><input type=\"hidden\" name=\"purpose\" value=\"\">", visit.Html);
            var posted = await kit.SendFormAsync("/confirm", admin.Who, ("next", next));
            Assert.Equal("/", StartAppKit.Location(posted.Response));
        }
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);
        Assert.Equal("/people", StartAppKit.Location((await kit.SendFormAsync("/confirm", admin.Who, ("next", "/people"))).Response));
        // the confirm page is for a person who is signed in
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.VisitAsync("/confirm", null)).Response.StatusCode);
    }

    [Fact]
    public async Task A_person_of_the_hub_confirms_with_the_same_button_and_a_press_is_never_a_failure_that_counts()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db);
        await using var _ = kit;

        // there is nothing to get wrong, so nothing locks: twenty presses are twenty presses
        for (var tries = 0; tries < 20; tries++)
        {
            await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);
            Assert.Equal(HttpStatusCode.SeeOther, (await kit.SendFormAsync("/confirm", admin.Who, ("purpose", "test.step"), ("next", "/"))).Response.StatusCode);
        }
        Assert.DoesNotContain(await kit.Accounts.Audit.ListForUserAsync(admin.Id, 50), e => e.Event == "stepup.failed");

        // a person of the hub has no password here and asks for nothing else: the same page, the same button
        var hubPerson = await kit.Accounts.Hub.SignInAsync(new HubIdentity("hub-sub-1", "hub-sid-1", "hubby", "member"), TestAccounts.Ip, "agent");
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = (select id from users where name = 'hubby')");
        var who = new TestPerson(Guid.Empty, hubPerson.Value.Token, "");
        var (page, html) = await kit.VisitAsync("/confirm?next=%2F", who);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Press the button to confirm.", StartAppKit.Plain(html));
        Assert.DoesNotContain("name=\"proof\"", html);
        Assert.DoesNotContain("Sign in at", StartAppKit.Plain(html));
    }
}
