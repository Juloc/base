using Base.Accounts;

namespace Base.Tests;

/// <summary>First setup, sign-in and the account of a person, against a real database.</summary>
public class AccountServiceTests
{
    [Fact]
    public async Task The_first_account_needs_the_setup_code_from_the_log()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        Assert.True(await a.Service.SetupNeededAsync());

        var wrong = await a.Service.BeginSetupAsync("WRONG-CODE-0000", "jul", TestAccounts.Password, TestAccounts.Ip);
        Assert.Equal("setup.code", wrong.Error!.Code);
        Assert.Equal(403, wrong.Error.Status);
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from users"));

        await a.SetUpAsync();
        Assert.False(await a.Service.SetupNeededAsync());
        var again = await a.Service.BeginSetupAsync(a.SetupCode.Value, "eve", TestAccounts.Password, TestAccounts.Ip);
        Assert.Equal("setup.done", again.Error!.Code);
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from users"));
    }

    [Fact]
    public async Task Setup_refuses_weak_input_and_guessing_the_code_locks()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        Assert.Equal("account.name", (await a.Service.BeginSetupAsync(a.SetupCode.Value, "no spaces", TestAccounts.Password, TestAccounts.Ip)).Error!.Code);
        var weak = await a.Service.BeginSetupAsync(a.SetupCode.Value, "jul", "short", TestAccounts.Ip);
        Assert.Equal("password.short", weak.Error!.Code);
        Assert.Equal("password.short", weak.Error.Fields!["password"]);

        for (var i = 0; i < 5; i++) await a.Service.BeginSetupAsync("nope", "jul", TestAccounts.Password, "192.0.2.99");
        var locked = await a.Service.BeginSetupAsync(a.SetupCode.Value, "jul", TestAccounts.Password, "192.0.2.99");
        Assert.Equal(429, locked.Error!.Status);
        Assert.True(locked.Error.RetryAfter > 0);
    }

    [Fact]
    public async Task Nothing_in_the_database_can_be_used_to_sign_in()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, _, recovery) = await a.SetUpAsync();

        Assert.StartsWith("argon2id$", await db.ScalarAsync<string>("select password_hash from users"));
        var storedSecret = await db.ScalarAsync<string>("select totp_secret from users");
        Assert.NotEqual(secret, storedSecret);
        Assert.DoesNotContain(secret, storedSecret);                                      // encrypted, the key is not in the database
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from recovery_codes where code_hash = any($1)", (object)recovery));
        Assert.Equal((long)RecoveryCodes.Count, await db.ScalarAsync<long>("select count(*) from recovery_codes"));
    }

    [Fact]
    public async Task Sign_in_needs_password_and_second_factor_and_fails_the_same_way_for_every_reason()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, _, _) = await a.SetUpAsync();
        a.NextStep();

        var wrongPassword = await a.Service.LoginAsync("jul", "wrong password 123", a.Code(secret), TestAccounts.Ip, null);
        var wrongCode = await a.Service.LoginAsync("jul", TestAccounts.Password, "000000", TestAccounts.Ip, null);
        var noCode = await a.Service.LoginAsync("jul", TestAccounts.Password, null, TestAccounts.Ip, null);
        var unknown = await a.Service.LoginAsync("nobody", TestAccounts.Password, a.Code(secret), TestAccounts.Ip, null);
        foreach (var r in new[] { wrongPassword, wrongCode, noCode, unknown })
        {
            Assert.Equal("auth.failed", r.Error!.Code);
            Assert.Equal(401, r.Error.Status);
            Assert.Equal(wrongPassword.Error!.Message, r.Error.Message);
        }

        var ok = await a.Service.LoginAsync(" JUL ", TestAccounts.Password, a.Code(secret), TestAccounts.Ip, "agent");
        Assert.True(ok.Ok, ok.Error?.Code);
        Assert.Equal("jul", ok.Value.User);
        Assert.Contains(Roles.Admin, ok.Value.Roles);
    }

    [Fact]
    public async Task A_one_time_code_works_once_also_for_two_requests_at_once()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, _, _) = await a.SetUpAsync();

        // the code of the setup is spent
        Assert.Equal("auth.failed", (await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(secret), TestAccounts.Ip, null)).Error!.Code);

        a.NextStep();
        var code = a.Code(secret);
        var both = await Task.WhenAll(a.Service.LoginAsync("jul", TestAccounts.Password, code, "192.0.2.1", null), a.Service.LoginAsync("jul", TestAccounts.Password, code, "192.0.2.2", null));
        Assert.Single(both, r => r.Ok);
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (_, _, recovery) = await a.SetUpAsync();

        var first = await a.Service.LoginAsync("jul", TestAccounts.Password, recovery[0].ToLowerInvariant(), TestAccounts.Ip, null);
        Assert.True(first.Ok, first.Error?.Code);
        Assert.Equal(RecoveryCodes.Count - 1, first.Value.RecoveryLeft);
        var second = await a.Service.LoginAsync("jul", TestAccounts.Password, recovery[0], TestAccounts.Ip, null);
        Assert.Equal("auth.failed", second.Error!.Code);
    }

    [Fact]
    public async Task Wrong_attempts_lock_the_account_even_for_the_right_password()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, _, _) = await a.SetUpAsync();
        a.NextStep();

        for (var i = 0; i < 5; i++)
            Assert.Equal(401, (await a.Service.LoginAsync("jul", "wrong password 123", "000000", "192.0.2." + (20 + i), null)).Error!.Status);     // from changing addresses
        var locked = await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(secret), "192.0.2.50", null);
        Assert.Equal(429, locked.Error!.Status);
        Assert.InRange(locked.Error.RetryAfter, 1, 30);

        a.Clock.Advance(TimeSpan.FromSeconds(31));
        var ok = await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(secret), "192.0.2.50", null);
        Assert.True(ok.Ok, ok.Error?.Code);
    }

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_signs_out_the_other_devices()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, token, _) = await a.SetUpAsync();
        a.NextStep();
        var other = await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(secret), TestAccounts.Ip, null);
        var me = (await a.Sessions.ResolveAsync(token, rotate: false))!;

        Assert.Equal("password.current", (await a.Service.ChangePasswordAsync(me, "not my password", "another good password", TestAccounts.Ip)).Error!.Code);
        Assert.Equal("password.short", (await a.Service.ChangePasswordAsync(me, TestAccounts.Password, "short", TestAccounts.Ip)).Error!.Code);
        Assert.Equal("password.same", (await a.Service.ChangePasswordAsync(me, TestAccounts.Password, TestAccounts.Password, TestAccounts.Ip)).Error!.Code);

        Assert.True((await a.Service.ChangePasswordAsync(me, TestAccounts.Password, "another good password", TestAccounts.Ip)).Ok);
        Assert.NotNull(await a.Sessions.ResolveAsync(token, rotate: false));                       // this device stays
        Assert.Null(await a.Sessions.ResolveAsync(other.Value.Token, rotate: false));              // the other one is out

        a.NextStep();
        Assert.Equal("auth.failed", (await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(secret), TestAccounts.Ip, null)).Error!.Code);
        a.NextStep();
        Assert.True((await a.Service.LoginAsync("jul", "another good password", a.Code(secret), TestAccounts.Ip, null)).Ok);
    }

    [Fact]
    public async Task A_new_authenticator_replaces_the_old_one_and_the_recovery_codes()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (oldSecret, token, oldRecovery) = await a.SetUpAsync();
        var me = (await a.Sessions.ResolveAsync(token, rotate: false))!;

        Assert.Equal("password.current", (await a.Service.BeginTotpChangeAsync(me, "not my password", TestAccounts.Ip)).Error!.Code);
        Assert.Equal("totp.expired", (await a.Service.FinishTotpChangeAsync(me, "123456", TestAccounts.Ip)).Error!.Code);

        var begin = await a.Service.BeginTotpChangeAsync(me, TestAccounts.Password, TestAccounts.Ip);
        Assert.True(begin.Ok);
        Assert.Contains("issuer=Test%20App", begin.Value.Uri);
        Assert.Equal("totp.wrong", (await a.Service.FinishTotpChangeAsync(me, "000000", TestAccounts.Ip)).Error!.Code);
        var finish = await a.Service.FinishTotpChangeAsync(me, a.Code(begin.Value.Secret), TestAccounts.Ip);
        Assert.True(finish.Ok, finish.Error?.Code);
        Assert.Equal(RecoveryCodes.Count, finish.Value.Length);

        a.NextStep();
        Assert.Equal("auth.failed", (await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(oldSecret), TestAccounts.Ip, null)).Error!.Code);
        Assert.Equal("auth.failed", (await a.Service.LoginAsync("jul", TestAccounts.Password, oldRecovery[0], TestAccounts.Ip, null)).Error!.Code);
        Assert.True((await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(begin.Value.Secret), TestAccounts.Ip, null)).Ok);

        // a requested key that nobody confirmed runs out
        var late = await a.Service.BeginTotpChangeAsync(me, TestAccounts.Password, TestAccounts.Ip);
        a.Clock.Advance(AccountService.TotpChangeLifetime + TimeSpan.FromSeconds(1));
        Assert.Equal("totp.expired", (await a.Service.FinishTotpChangeAsync(me, a.Code(late.Value.Secret), TestAccounts.Ip)).Error!.Code);
    }

    [Fact]
    public async Task What_happens_to_an_account_is_written_to_its_history_without_secrets()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (secret, token, _) = await a.SetUpAsync();
        var me = (await a.Sessions.ResolveAsync(token, rotate: false))!;
        await a.Service.LoginAsync("jul", "wrong password 123", "000000", TestAccounts.Ip, null);
        await a.Service.ChangePasswordAsync(me, TestAccounts.Password, "another good password", TestAccounts.Ip);
        await a.Service.LogoutAsync(me, TestAccounts.Ip);

        var events = (await a.Service.HistoryAsync(me)).Select(e => e.Event).ToArray();
        Assert.Equal(["logout", "password.changed", "login.failed", "setup.done"], events);
        var all = string.Join(' ', (await a.Audit.ListAsync(100)).Select(e => e.Event + e.Detail + e.Ip));
        Assert.DoesNotContain(secret, all);
        Assert.DoesNotContain("password 123", all);
        Assert.Null(await a.Sessions.ResolveAsync(token, rotate: false));
    }

    [Fact]
    public async Task The_hub_decides_the_role_also_of_the_last_administrator_and_open_sessions_get_it_at_once()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var ct = TestContext.Current.CancellationToken;
        var first = await a.Hub.SignInAsync(new HubIdentity("sub-anna", "sid-1", "anna", "admin"), TestAccounts.Ip, "test agent", ct);
        Assert.True(first.Ok);
        Assert.Equal(["admin"], (await a.WhoAsync(first.Value.Token)).Roles);

        // the only active administrator: the hub says member, and the hub decides (decision 384, owner of 7 December 2026): the role changes, the sign-in works
        var again = await a.Hub.SignInAsync(new HubIdentity("sub-anna", "sid-2", "anna", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.True(again.Ok);
        Assert.Equal(["member"], again.Value.Roles);
        Assert.Equal("member", (await a.Users.FindByHubSubAsync("sub-anna", ct))!.Role);
        Assert.Equal(0L, await a.Users.CountActiveAdminsAsync(ct));

        // the session that was open before has the new role at once
        Assert.Equal(["member"], (await a.WhoAsync(first.Value.Token)).Roles);

        // the history says so, and nothing says that a role was kept
        var detail = await db.ScalarAsync<string>("select detail from account_audit where event = 'person.role' and user_name = 'anna'");
        Assert.Equal("by the central sign-in, admin to member", detail);
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from account_audit where event = 'hub.role_kept'"));
    }

    [Fact]
    public async Task When_the_hub_took_admin_from_the_last_administrator_only_the_role_admin_comes_in_from_the_hub_until_one_exists()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var ct = TestContext.Current.CancellationToken;
        await a.Hub.SignInAsync(new HubIdentity("sub-anna", "sid-1", "anna", "admin"), TestAccounts.Ip, "test agent", ct);
        await a.Hub.SignInAsync(new HubIdentity("sub-anna", "sid-2", "anna", "member"), TestAccounts.Ip, "test agent", ct);      // the hub demotes the last administrator
        Assert.Equal(0L, await a.Users.CountActiveAdminsAsync(ct));

        // AUTH-09 holds again: another person without the role admin is refused and made nobody
        var refused = await a.Hub.SignInAsync(new HubIdentity("sub-bert", "sid-3", "bert", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.False(refused.Ok);
        Assert.Equal("hub.no_admin_yet", refused.Error!.Code);
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from users where hub_sub = 'sub-bert'"));

        // a person the hub gives the role admin is let in and is the administrator; then the others come in with their roles again
        var admin = await a.Hub.SignInAsync(new HubIdentity("sub-cora", "sid-4", "cora", "admin"), TestAccounts.Ip, "test agent", ct);
        Assert.True(admin.Ok);
        Assert.Equal(1L, await a.Users.CountActiveAdminsAsync(ct));
        var bert = await a.Hub.SignInAsync(new HubIdentity("sub-bert", "sid-5", "bert", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.True(bert.Ok);

        // the protection of AUTH-12 inside the app stays: the people page cannot take the role from the last administrator
        var cora = (await a.Users.FindByHubSubAsync("sub-cora", ct))!;
        Assert.False(await a.Users.TrySetRoleAsync(cora.Id, "member", ct));
    }

    [Fact]
    public async Task While_no_administrator_exists_a_central_sign_in_needs_the_role_admin_and_nobody_else_is_made_a_person()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var ct = TestContext.Current.CancellationToken;

        // a fresh app that the hub's installer linked: the hub gives the first person a role of the app, but not admin, so nothing is made
        foreach (var role in new[] { "member", "viewer" })
        {
            var refused = await a.Hub.SignInAsync(new HubIdentity("sub-mia", "sid-1", "mia", role), TestAccounts.Ip, "test agent", ct);
            Assert.False(refused.Ok);
            Assert.Equal("hub.no_admin_yet", refused.Error!.Code);
        }
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from users"));
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from sessions"));
        Assert.Equal(2L, await db.ScalarAsync<long>("select count(*) from account_audit where event = 'hub.refused' and detail = 'no administrator yet'"));
        Assert.True(await a.Service.SetupNeededAsync(ct));                                                     // the app is still fresh: the setup code still works

        // the owner of the hub arrives with the role admin: the first person, and the administrator
        var first = await a.Hub.SignInAsync(new HubIdentity("sub-owner", "sid-2", "owner", "admin"), TestAccounts.Ip, "test agent", ct);
        Assert.True(first.Ok);
        Assert.Equal(["admin"], first.Value.Roles);
        Assert.Equal("admin", (await a.Users.FindByHubSubAsync("sub-owner", ct))!.Role);
        Assert.Equal(1L, await a.Users.CountActiveAdminsAsync(ct));
        Assert.False(await a.Service.SetupNeededAsync(ct));

        // from then on the people the owner gave a role come in with it
        var member = await a.Hub.SignInAsync(new HubIdentity("sub-mia", "sid-3", "mia", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.True(member.Ok);
        Assert.Equal(["member"], member.Value.Roles);
        Assert.Equal(2L, await db.ScalarAsync<long>("select count(*) from users"));

        // and when the last administrator is gone again (blocked), the rule is the same as for a fresh app: no new person without the role admin
        await a.Users.SetStateAsync((await a.Users.FindByHubSubAsync("sub-owner", ct))!.Id, PersonState.Blocked, ct);
        var late = await a.Hub.SignInAsync(new HubIdentity("sub-ben", "sid-4", "ben", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.Equal("hub.no_admin_yet", late.Error!.Code);
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from users where hub_sub = 'sub-ben'"));
    }

    [Fact]
    public async Task An_active_administrator_who_signs_in_by_password_counts_so_a_central_sign_in_with_another_role_works_and_a_begun_setup_does_not_count()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var ct = TestContext.Current.CancellationToken;

        // a setup that was begun and not finished is no administrator: nobody can sign in with it, so a central person without the role admin is still refused
        Assert.True((await a.Service.BeginSetupAsync(a.SetupCode.Value, "jul", TestAccounts.Password, TestAccounts.Ip)).Ok);
        var early = await a.Hub.SignInAsync(new HubIdentity("sub-mia", "sid-1", "mia", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.Equal("hub.no_admin_yet", early.Error!.Code);

        // a finished setup is an active administrator of the app's own sign-in: the rule is about whether somebody administers, not about where they came from
        var (_, token, _) = await a.SetUpAsync();
        Assert.NotNull(token);
        Assert.Equal(1L, await a.Users.CountActiveAdminsAsync(ct));
        var member = await a.Hub.SignInAsync(new HubIdentity("sub-mia", "sid-2", "mia", "member"), TestAccounts.Ip, "test agent", ct);
        Assert.True(member.Ok);
        Assert.Equal(["member"], member.Value.Roles);
    }

    [Fact]
    public async Task Setup_stays_closed_while_a_person_of_the_hub_is_the_only_account()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        Assert.True(await a.Service.SetupNeededAsync());

        // a begun setup (no confirmed authenticator yet) does not close it
        var begin = await a.Service.BeginSetupAsync(a.SetupCode.Value, "jul", TestAccounts.Password, TestAccounts.Ip);
        Assert.True(begin.Ok);
        Assert.True(await a.Service.SetupNeededAsync());
        await db.ExecAsync("delete from users");

        // a person of the hub alone is an account that can sign in
        Assert.True((await a.Hub.SignInAsync(new HubIdentity("sub-anna", "sid-1", "anna", "admin"), TestAccounts.Ip, "test agent")).Ok);
        Assert.False(await a.Service.SetupNeededAsync());
        var refused = await a.Service.BeginSetupAsync(a.SetupCode.Value, "eve", TestAccounts.Password, TestAccounts.Ip);
        Assert.Equal("setup.done", refused.Error!.Code);
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from users"));
    }

    // ---- AUTH-15: confirm it is you ----

    [Fact]
    public async Task A_dangerous_step_needs_a_confirmation_of_the_last_minutes()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (_, token, _) = await a.SetUpAsync();
        var who = await a.WhoAsync(token);

        // the sign-in with password and code is a proof of its own: right after it the step passes without asking
        Assert.True((await a.Service.RequireConfirmedAsync(who, null, TestAccounts.Ip, "bank.key")).Ok);
        var state = (await a.Service.StepUpStateAsync(who))!;
        Assert.Equal((StepUpWays.Password, true), (state.Way, state.Fresh));
        Assert.InRange(state.Until!.Value, a.Clock.GetUtcNow() + AccountService.StepUpWindow - TimeSpan.FromSeconds(1), a.Clock.GetUtcNow() + AccountService.StepUpWindow);
        // five minutes later it does not
        a.Clock.Advance(AccountService.StepUpWindow + TimeSpan.FromSeconds(1));
        var needed = await a.Service.RequireConfirmedAsync(who, null, TestAccounts.Ip, "bank.key");
        Assert.Equal("stepup.needed", needed.Error!.Code);
        Assert.Equal(403, needed.Error.Status);
        Assert.False((await a.Service.StepUpStateAsync(who))!.Fresh);

        // the password sent with the request confirms, and the proof then stands for this session for five minutes
        Assert.True((await a.Service.RequireConfirmedAsync(who, TestAccounts.Password, TestAccounts.Ip, "bank.key")).Ok);
        a.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.True((await a.Service.RequireConfirmedAsync(who, null, TestAccounts.Ip, "bank.key")).Ok);
        // ... for this session only: another device has its own proof (here its sign-in two minutes ago), the first one's ran out
        a.NextStep();
        var other = (await a.Service.LoginAsync("jul", TestAccounts.Password, a.Code(await SecretOf(a)), "192.0.2.8", "other")).Value.Token;
        a.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True((await a.Service.RequireConfirmedAsync(await a.WhoAsync(other), null, "192.0.2.8", "bank.key")).Ok);
        Assert.Equal("stepup.needed", (await a.Service.RequireConfirmedAsync(who, null, TestAccounts.Ip, "bank.key")).Error!.Code);

        // the history says what it was for; never the password
        var history = await a.Audit.ListForUserAsync(who.UserId, 20);
        var ok = Assert.Single(history, e => e.Event == "stepup.ok");
        Assert.Equal("bank.key", ok.Detail);
        Assert.DoesNotContain(history, e => (e.Detail ?? "").Contains(TestAccounts.Password, StringComparison.Ordinal));
    }

    private static async Task<string> SecretOf(TestAccounts a) =>
        (await a.Users.FindByNameAsync("jul"))!.TotpSecret;

    [Fact]
    public async Task A_wrong_password_when_confirming_counts_and_locks()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var (_, token, _) = await a.SetUpAsync();
        var who = await a.WhoAsync(token);

        for (var i = 0; i < 5; i++)
        {
            var wrong = await a.Service.ConfirmAsync(who, "not the password", TestAccounts.Ip, "dns.key");
            Assert.Equal("password.current", wrong.Error!.Code);
            Assert.Equal("password.current", wrong.Error.Fields!["current"]);
        }
        // locked, also for the right password, and it counted against the same account as the account's own page (AUTH-05)
        var locked = await a.Service.ConfirmAsync(who, TestAccounts.Password, TestAccounts.Ip, "dns.key");
        Assert.Equal("too_many", locked.Error!.Code);
        Assert.Equal("too_many", (await a.Service.ChangePasswordAsync(who, TestAccounts.Password, "another long password", TestAccounts.Ip)).Error!.Code);
        Assert.Equal(5, (await a.Audit.ListForUserAsync(who.UserId, 20)).Count(e => e.Event == "stepup.failed" && e.Detail == "dns.key"));

        a.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await a.Service.ConfirmAsync(who, TestAccounts.Password, TestAccounts.Ip, "dns.key")).Ok);
        // the lock of the account is lifted by the success; nothing of a confirmation is a way in by itself (no session, no cookie)
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from sessions"));
    }
}

