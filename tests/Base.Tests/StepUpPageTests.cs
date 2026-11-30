using System.Net;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Npgsql;
using Skeleton;

namespace Base.Tests;

/// <summary>
/// "Confirm it is you" (step 6a, AUTH-15), in the two layers. The framework: a service that declares a step-up is refused with its own code unless the session was confirmed in the last five minutes, before anything is read or written.
/// The pages: the pipeline leads the person to the confirm page and back (<c>next</c> only a path of this server), a wrong password counts and locks like a sign-in, and the hub's own way is not here yet.
/// </summary>
public class StepUpPageTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private sealed class Sessions(Caller? who) : ICallerReader, ISessionGate
    {
        public ValueTask<CallerRead> ReadAsync(SqlScope sql, string sessionToken, CancellationToken ct) => ValueTask.FromResult(new CallerRead(who, null));
        public ValueTask<bool> HoldsAsync(SqlTx tx, Caller caller, CancellationToken ct) => ValueTask.FromResult(true);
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

    private static async Task<(SkeletonKit Kit, RealPerson Admin)> StartAsync(TestDb db)
    {
        var kit = await SkeletonKit.StartAsync(db);
        var admin = await kit.AddRealPersonAsync("root", "admin");
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);               // not confirmed: as a session that was started long ago
        return (kit, admin);
    }

    [Fact]
    public async Task The_confirm_page_asks_for_the_password_leads_back_and_the_step_then_passes()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db);
        await using var _ = kit;
        var mia = await kit.AddPersonAsync("mia", "member");
        var delete = $"/people/{mia.Id}/delete";

        var detour = await kit.SendFormAsync(delete, admin.Who);
        Assert.Equal(HttpStatusCode.SeeOther, detour.Response.StatusCode);
        var confirm = SkeletonKit.Location(detour.Response);
        Assert.Equal($"/confirm?purpose=people.delete&next=%2Fpeople%2F{mia.Id}%2Fdelete", confirm);

        var (page, html) = await kit.VisitAsync(confirm, admin.Who);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var text = SkeletonKit.Plain(html);
        Assert.Contains("Confirm it is you", text);
        Assert.Contains("Enter your password. The confirmation then holds on this device for five minutes.", text);
        Assert.Contains("name=\"purpose\" value=\"people.delete\"", html);
        Assert.Contains($"name=\"next\" value=\"/people/{mia.Id}/delete\"", html);

        // a wrong password stands at its field and is counted: written to the history and, in the end, locked like a sign-in
        var wrong = await kit.SendFormAsync("/confirm", admin.Who, ("proof", "not the password"), ("purpose", "people.delete"), ("next", delete));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.Response.StatusCode);
        Assert.Contains("The current password is not right.", wrong.Html);
        Assert.Contains("stepup.failed", string.Join(' ', await db.Data.QueryAsync("select event from account_audit", r => r.GetString(0), TestContext.Current.CancellationToken)));
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from users where id = $1", mia.Id));
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.SendFormAsync(delete, admin.Who)).Response.StatusCode);   // still not confirmed: still the detour

        // the right password: back to where the person came from, with a hint, and the step passes now
        var ok = await kit.SendFormAsync("/confirm", admin.Who, ("proof", TestAccounts.Password), ("purpose", "people.delete"), ("next", delete));
        Assert.Equal(HttpStatusCode.SeeOther, ok.Response.StatusCode);
        Assert.Equal(delete, SkeletonKit.Location(ok.Response));
        Assert.Contains("stepup.ok", string.Join(' ', await db.Data.QueryAsync("select event || ' ' || coalesce(detail, '') from account_audit", r => r.GetString(0), TestContext.Current.CancellationToken)));
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.SendFormAsync(delete, admin.Who)).Response.StatusCode);
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from users where id = $1", mia.Id));
        // while the proof stands the confirm page leads on at once
        Assert.Equal("/people", SkeletonKit.Location((await kit.VisitAsync("/confirm?next=%2Fpeople", admin.Who)).Response));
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
            var posted = await kit.SendFormAsync("/confirm", admin.Who, ("proof", TestAccounts.Password), ("next", next));
            Assert.Equal("/", SkeletonKit.Location(posted.Response));
        }
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", admin.Id);
        Assert.Equal("/people", SkeletonKit.Location((await kit.SendFormAsync("/confirm", admin.Who, ("proof", TestAccounts.Password), ("next", "/people"))).Response));
        // the confirm page is for a person who is signed in
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.VisitAsync("/confirm", null)).Response.StatusCode);
    }

    [Fact]
    public async Task Wrong_proofs_lock_the_confirmation_like_a_sign_in_and_the_hub_way_says_it_is_not_here_yet()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db);
        await using var _ = kit;

        var last = HttpStatusCode.OK;
        var tries = 0;
        for (; tries < 20 && last != HttpStatusCode.TooManyRequests; tries++)
            last = (await kit.SendFormAsync("/confirm", admin.Who, ("proof", "wrong " + tries), ("next", "/"))).Response.StatusCode;
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
        var locked = await kit.SendFormAsync("/confirm", admin.Who, ("proof", TestAccounts.Password), ("next", "/"));
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.Response.StatusCode);
        Assert.Contains("Too many attempts.", locked.Html);
        Assert.Null(await db.ScalarAsync<DateTimeOffset?>("select confirmed_at from sessions where user_id = $1", admin.Id));

        // a person of the hub without a password here confirms at the hub: not on this page yet, and it says so
        var hubPerson = await kit.Accounts.Hub.SignInAsync(new HubIdentity("hub-sub-1", "hub-sid-1", "hubby", "member"), TestAccounts.Ip, "agent");
        await db.ExecAsync("update sessions set confirmed_at = null where user_id = (select id from users where name = 'hubby')");
        var (page, html) = await kit.VisitAsync("/confirm?next=%2F", new TestPerson(Guid.Empty, hubPerson.Value.Token, ""));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("This is not possible from this page yet.", SkeletonKit.Plain(html));
        Assert.DoesNotContain("name=\"proof\"", html);
    }
}
