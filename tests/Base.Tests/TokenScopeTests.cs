using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The scope of an access token (decision 1088, SEC-10): a key opens the door of its scope and no other. The app of these tests declares the scope <c>drive</c> (a person may give it to themself) and <c>sync</c> (not), and a door <c>/dav</c> behind <see cref="KeyDoor"/>.
/// Throwaway values only.
/// </summary>
public class TokenScopeTests
{
    private static readonly string[] Dav = ["GET", "PUT", "DELETE", "OPTIONS", "HEAD", "PROPFIND", "PROPPATCH", "MKCOL", "COPY", "MOVE", "LOCK", "UNLOCK"];

    private static BaseAppOptions WithDrive(BaseAppOptions o) => o with
    {
        TokenScopes = [new("drive", "tokens.title", SelfService: true, "items.read"), new("sync", "tokens.intro", SelfService: false, "items.read")],
        RawDoors = [.. o.RawDoors, .. Dav.Select(m => new RawDoor(m, "/dav/{**path}", DoorProof.ScopedKey, "drive"))],
    };

    private static Task<StartAppKit> StartAsync(TestDb db, bool https = true, Func<BaseAppOptions, BaseAppOptions>? change = null, bool door = true) => StartAppKit.StartAsync(db, https: https,
        options: o => change is null ? WithDrive(o) : change(WithDrive(o)),
        map: door ? app => app.MapMethods("/dav/{**path}", Dav, (HttpContext ctx) => KeyDoor.RunAsync(ctx, "drive", (_, caller) => ctx.Response.WriteAsync($"{caller.Name}|{caller.TokenScope}|{caller.Via}"))) : null);

    private static async Task<(string Token, Guid Id)> KeyAsync(TestDb db, Guid person, string scope, bool readOnly = false)
    {
        await using var tx = await SqlTx.BeginAsync(db.Data, TestContext.Current.CancellationToken);
        var made = (await new AccessTokenStore(db.Data).CreateAsync(tx, person, person, "the laptop", 30, readOnly, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken, scope))!;
        await tx.CommitAsync(TestContext.Current.CancellationToken);
        return (made.Token, made.Id);
    }

    private static string Basic(string token, string user = "anything") => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + token));

    private static async Task<(HttpStatusCode Status, string Body, HttpResponseMessage Response)> SendAsync(StartAppKit kit, string? authorization, string method = "PROPFIND", string url = "/dav/a/b.txt", params (string, string)[] headers)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (authorization is not null) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
        var response = await kit.Client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response);
    }

    /// <summary>The answer as a client can tell it apart: status, challenge and body.</summary>
    private static string Shown((HttpStatusCode Status, string Body, HttpResponseMessage Response) r) => $"{(int)r.Status} {r.Response.Headers.WwwAuthenticate} {r.Body}";

    // ---- the door ----

    [Fact]
    public async Task A_key_of_the_scope_opens_the_door_by_basic_or_bearer_and_no_key_is_asked_for_one()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive");

        foreach (var method in Dav)
        {
            var (status, body, _) = await SendAsync(kit, Basic(key), method);
            Assert.Equal(HttpStatusCode.OK, status);
            if (method != "HEAD") Assert.Equal("anna|drive|Token", body);
        }
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, "Bearer " + key)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(key, ""), url: "/dav")).Status);
        var none = await SendAsync(kit, null);
        Assert.Equal(HttpStatusCode.Unauthorized, none.Status);
        Assert.StartsWith("Basic realm=", none.Response.Headers.WwwAuthenticate.ToString());
        Assert.DoesNotContain(key, kit.Logs.All);
        Assert.DoesNotContain(Basic(key)["Basic ".Length..], kit.Logs.All);
    }

    [Fact]
    public async Task A_key_of_another_scope_is_answered_like_an_unknown_one_in_both_directions()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "admin");
        var (tools, _) = await KeyAsync(db, anna.Id, TokenScope.Tools);
        var (drive, _) = await KeyAsync(db, anna.Id, "drive");
        var (sync, _) = await KeyAsync(db, anna.Id, "sync");
        var unknown = AccessTokenStore.NewToken();

        var expected = Shown(await SendAsync(kit, Basic(unknown)));
        Assert.Equal(expected, Shown(await SendAsync(kit, Basic(tools))));
        Assert.Equal(expected, Shown(await SendAsync(kit, "Bearer " + tools)));
        Assert.Equal(expected, Shown(await SendAsync(kit, Basic(sync))));

        var door = Shown(await SendAsync(kit, "Bearer " + unknown, "POST", "/api/mcp/v1"));
        Assert.Contains("invalid_token", door);
        Assert.Equal(door, Shown(await SendAsync(kit, "Bearer " + drive, "POST", "/api/mcp/v1")));
        // the tool door takes no Basic at all
        Assert.Contains("missing_token", Shown(await SendAsync(kit, Basic(tools), "POST", "/api/mcp/v1")));
        // nothing but the right key was marked as used
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from access_tokens where last_used_at is not null"));
    }

    [Fact]
    public async Task An_ended_key_and_the_key_of_a_blocked_person_and_a_cookie_alone_open_nothing()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (revoked, revokedId) = await KeyAsync(db, anna.Id, "drive");
        var (expired, expiredId) = await KeyAsync(db, anna.Id, "drive");
        var (good, _) = await KeyAsync(db, anna.Id, "drive");
        await db.ExecAsync("update access_tokens set revoked_at = now() where id = $1", revokedId);
        await db.ExecAsync("update access_tokens set created_at = now() - interval '40 days', expires_at = now() - interval '1 minute' where id = $1", expiredId);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, Basic(revoked))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, Basic(expired))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, null, headers: ("Cookie", StartAppKit.Cookie + "=" + anna.Token))).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(good))).Status);
        await db.ExecAsync("update users set state = 'blocked' where id = $1", anna.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, Basic(good))).Status);
    }

    [Fact]
    public async Task Without_https_the_door_is_403_and_asks_for_no_password()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db, https: false);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive");
        foreach (var authorization in new[] { Basic(key), "Bearer " + key, null })
        {
            var answer = await SendAsync(kit, authorization);
            Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
            Assert.Empty(answer.Response.Headers.WwwAuthenticate);
        }
    }

    [Fact]
    public async Task A_browser_is_refused_so_it_never_keeps_the_password()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive");
        foreach (var header in new (string, string)[] { ("Origin", "https://evil.example"), ("Origin", "https://localhost"), ("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Site", "none") })
        {
            var answer = await SendAsync(kit, Basic(key), "GET", headers: header);
            Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
            Assert.Empty(answer.Response.Headers.WwwAuthenticate);
        }
    }

    [Fact]
    public async Task A_header_that_is_too_long_or_broken_is_a_wrong_key()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive");
        foreach (var bad in new[] { Basic(key, new string('u', 2000)), "Basic !!!", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(key)), "Bearer " + key + new string('x', 200), Basic(key + new string('x', 200)) })
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, bad)).Status);
    }

    [Fact]
    public async Task Wrong_keys_are_counted_with_the_wrong_tokens_and_a_right_one_is_never_locked()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "admin");
        var (tools, _) = await KeyAsync(db, anna.Id, TokenScope.Tools);
        var (drive, _) = await KeyAsync(db, anna.Id, "drive");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) statuses.Add((await SendAsync(kit, Basic(tools))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, statuses[0]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
        var other = await SendAsync(kit, "Bearer " + drive, "POST", "/api/mcp/v1");
        Assert.Equal(HttpStatusCode.TooManyRequests, other.Status);                       // the same count of the address
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(drive))).Status);
    }

    [Fact]
    public async Task A_read_only_key_reads_and_never_writes()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive", readOnly: true);
        foreach (var method in Dav)
            Assert.Equal(method is "GET" or "HEAD" or "OPTIONS" or "PROPFIND" ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await SendAsync(kit, Basic(key), method)).Status);
    }

    [Fact]
    public async Task The_check_inside_a_write_asks_for_the_scope_the_key_came_with()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, id) = await KeyAsync(db, anna.Id, "drive");
        var ct = TestContext.Current.CancellationToken;
        await using var sql = new SqlScope(kit.App.Services.GetRequiredService<DataSources>().Read);
        var reader = kit.App.Services.GetRequiredService<TokenCallerReader>();
        Assert.Null((await reader.ReadAsync(sql, key, false, ct)).Caller);                  // without a scope said, only tool tokens
        var caller = (await reader.ReadKeyAsync(sql, Basic(key), "drive", "192.0.2.9", ct)).Caller!;
        var gate = kit.App.Services.GetRequiredService<ISessionGate>();
        await using var tx = await SqlTx.BeginAsync(db.Data, ct);
        Assert.True(await gate.HoldsAsync(tx, caller, ct));
        Assert.False(await gate.HoldsAsync(tx, caller with { TokenScope = null }, ct));
        await tx.RollbackAsync();
        await Assert.ThrowsAsync<ArgumentException>(async () => await reader.ReadKeyAsync(sql, Basic(key), TokenScope.Tools, "192.0.2.9", ct));
        Assert.Equal(id, caller.SessionId);
    }

    [Fact]
    public async Task The_right_of_the_scope_is_asked_at_every_call_and_when_a_key_is_made()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var session = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, session.Id, "drive");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(key))).Status);
        // the right is gone with the role: the next call is refused, and no new key is given
        await db.ExecAsync("update users set roles = '{nobody}' where id = $1", session.Id);
        var refused = await SendAsync(kit, Basic(key));
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Empty(refused.Body);
        var anna = await SessionCaller(kit, session);
        var made = await Run(kit, anna, kit.App.Services.GetRequiredService<CreateOwnKey>(), new NewOwnKey("drive", "pc", 30), CreateOwnKey.Purpose);
        Assert.Equal(ErrorKind.Forbidden, made.Error!.Kind);
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from access_tokens"));
        // the own keys can still be seen and ended
        Assert.Single((await Run(kit, anna, kit.App.Services.GetRequiredService<ListOwnKeys>(), "drive")).Value.Keys);
    }

    [Fact]
    public async Task A_right_key_has_a_limit_of_calls_a_minute_of_its_own()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db, change: o => o with { TokenScopes = [.. o.TokenScopes.Select(s => s with { CallsPerMinute = 3 })] });
        var anna = await kit.AddPersonAsync("anna", "member");
        var (key, _) = await KeyAsync(db, anna.Id, "drive");
        var (second, _) = await KeyAsync(db, anna.Id, "drive");
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(key))).Status);
        var over = await SendAsync(kit, Basic(key));
        Assert.Equal(HttpStatusCode.TooManyRequests, over.Status);
        Assert.InRange(over.Response.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(second))).Status);          // the limit is the key's, not the address's
        kit.Accounts.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(key))).Status);
    }

    [Fact]
    public async Task The_pages_that_sign_other_devices_out_say_that_the_keys_end_too_only_where_there_are_such_keys()
    {
        const string Says = "Keys you made yourself for a computer or a drive stop working too.";
        foreach (var scoped in new[] { true, false })
        {
            await using var db = await TestDb.CreateAsync(migrate: false);
            await using var kit = await StartAsync(db, https: false, change: scoped ? null : o => o with { TokenScopes = [], RawDoors = [] }, door: scoped);
            var anna = await kit.AddRealPersonAsync("anna", "admin");
            await db.ExecAsync("insert into user_settings (user_id, key, value) values ($1, 'lang', '\"en\"'::jsonb) on conflict (user_id, key) do update set value = excluded.value", anna.Id);
            foreach (var url in new[] { "/account/password", "/account/devices/end-others", "/account/authenticator" })
            {
                var page = await kit.VisitAsync(url, anna.Who);
                Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
                Assert.True(StartAppKit.Plain(page.Html).Contains(Says) == scoped, $"{url} with scopes: {scoped}");
            }
        }
    }

    // ---- the migration ----

    [Fact]
    public async Task A_key_that_was_there_before_the_migration_stays_a_tool_token()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var ct = TestContext.Current.CancellationToken;
        var all = AccountsModule.Migrations;
        var before = MigrationSet.From(all.Name, [.. all.Scripts.Where(s => !s.Id.EndsWith("/041_token_scope", StringComparison.Ordinal))]);
        Assert.Equal(all.Scripts.Count - 1, before.Scripts.Count);
        await new Migrator(db.Data, [before, BaseApp.Migrations]).RunAsync(ct);
        var person = Guid.NewGuid();
        var token = AccessTokenStore.NewToken();
        await db.ExecAsync("insert into users (id, name, password_hash, totp_secret, totp_confirmed, roles, state, created_at) select $1, 'anna', 'x', 'x', true, '{member}', 'active', now()", person);
        await db.ExecAsync("insert into access_tokens (id, user_id, name, hash, created_at, expires_at) values ($1, $2, 'old', $3, now(), now() + interval '30 days')", Guid.NewGuid(), person, AccessTokenStore.Hash(token));
        await new Migrator(db.Data, [all, BaseApp.Migrations]).RunAsync(ct);
        Assert.Equal(TokenScope.Tools, await db.ScalarAsync<string>("select scope from access_tokens"));
        await using var sql = new SqlScope(db.Data);
        var reader = new TokenCallerReader(db.Data, new LoginLimiter());
        Assert.NotNull((await reader.ReadAsync(sql, token, false, ct)).Caller);
        Assert.Null((await reader.ReadKeyAsync(sql, "Bearer " + token, "drive", "192.0.2.9", ct)).Caller);
    }

    // ---- an older program, and what ends the keys ----

    [Fact]
    public async Task An_older_program_that_knows_no_scope_never_finds_a_scoped_key()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "admin");
        var (drive, driveId) = await KeyAsync(db, anna.Id, "drive");
        var (tools, toolsId) = await KeyAsync(db, anna.Id, TokenScope.Tools);
        // the statement of the program before the scopes: the hash of the bare key and nothing else
        const string Old = "select count(*) from access_tokens where hash = $1";
        Assert.Equal(0, await db.ScalarAsync<long>(Old, SessionTokens.Hash(drive)));
        Assert.Equal(1, await db.ScalarAsync<long>(Old, SessionTokens.Hash(tools)));
        Assert.Equal(SessionTokens.Hash(tools), await db.ScalarAsync<string>("select hash from access_tokens where id = $1", toolsId));
        Assert.Equal(SessionTokens.Hash("drive:" + drive), await db.ScalarAsync<string>("select hash from access_tokens where id = $1", driveId));
    }

    [Fact]
    public async Task A_new_password_a_new_authenticator_and_signing_out_the_others_end_the_scoped_keys_and_no_tool_token()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var ct = TestContext.Current.CancellationToken;
        var anna = await kit.AddPersonAsync("anna", "admin");
        var bob = await kit.AddPersonAsync("bob", "admin");
        var users = kit.App.Services.GetRequiredService<UserStore>();
        var sessions = kit.App.Services.GetRequiredService<SessionStore>();
        await KeyAsync(db, anna.Id, TokenScope.Tools);
        await KeyAsync(db, bob.Id, "drive");
        async Task<long> Live(Guid person, string scope) => await db.ScalarAsync<long>("select count(*) from access_tokens where user_id = $1 and scope = $2 and revoked_at is null", person, scope);

        await KeyAsync(db, anna.Id, "drive");
        await users.SetPasswordAsync(anna.Id, "!not-a-password", endSessions: false, ct);      // a hash that is only made anew (at a sign-in) ends nothing
        Assert.Equal(1, await Live(anna.Id, "drive"));
        var ends = new (string What, Func<Task> Do)[]
        {
            ("password", () => users.SetPasswordAsync(anna.Id, "!not-a-password", endSessions: true, ct)),
            ("new authenticator", () => users.ReplaceTotpAsync(anna.Id, "made-up-secret", [], ct)),
            ("authenticator away", async () => Assert.True(await users.RemoveTotpAsync(anna.Id, null, ct))),
            ("sign out the others", () => sessions.DeleteOthersAsync(anna.Id, Guid.NewGuid(), ct)),
        };
        foreach (var (what, run) in ends)
        {
            if (await Live(anna.Id, "drive") == 0) await KeyAsync(db, anna.Id, "drive");
            await run();
            Assert.True(await Live(anna.Id, "drive") == 0, what);
            Assert.True(await Live(anna.Id, TokenScope.Tools) == 1, what);
        }
        Assert.Equal(1, await Live(bob.Id, "drive"));
    }

    // ---- the services of the person ----

    private static RequestScope Browser(StartAppKit kit, Caller caller, string? press)
    {
        var sp = kit.App.Services;
        var scope = new RequestScope(sp.GetRequiredService<DataSources>(), sp.GetRequiredService<ICallerReader>(), sp.GetRequiredService<ISessionGate>(), sp.GetRequiredService<Permissions>());
        scope.UseCaller(caller);
        if (press is not null) scope.ConfirmByButton(press);
        return scope;
    }

    private static async Task<Caller> SessionCaller(StartAppKit kit, TestPerson who)
    {
        await using var sql = new SqlScope(kit.App.Services.GetRequiredService<DataSources>().Read);
        return (await kit.App.Services.GetRequiredService<ICallerReader>().ReadAsync(sql, who.Token, false, TestContext.Current.CancellationToken)).Caller!;
    }

    private static async Task<Result<TOut>> Run<TIn, TOut>(StartAppKit kit, Caller caller, Service<TIn, TOut> service, TIn input, string? press = null)
    {
        await using var scope = Browser(kit, caller, press);
        return await scope.Run(service, input, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_person_makes_lists_and_ends_their_own_keys_only()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await SessionCaller(kit, await kit.AddPersonAsync("anna", "viewer"));
        var root = await SessionCaller(kit, await kit.AddPersonAsync("root", "admin"));
        var create = kit.App.Services.GetRequiredService<CreateOwnKey>();
        var list = kit.App.Services.GetRequiredService<ListOwnKeys>();
        var revoke = kit.App.Services.GetRequiredService<RevokeOwnKey>();
        var input = new NewOwnKey("drive", "  the laptop  ", 90);

        Assert.Equal(StepUpRule.NeededCode, (await Run(kit, anna, create, input)).Error!.Code);
        Assert.Equal(StepUpRule.NeededCode, (await Run(kit, anna with { Via = Via.Token }, create, input, CreateOwnKey.Purpose)).Error!.Code);
        var made = (await Run(kit, anna, create, input, CreateOwnKey.Purpose)).Value;
        Assert.Equal(SessionTokens.Hash("drive:" + made.Token), await db.ScalarAsync<string>("select hash from access_tokens"));
        Assert.Equal("drive", await db.ScalarAsync<string>("select scope from access_tokens"));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(kit, Basic(made.Token))).Status);

        var mine = (await Run(kit, anna, list, "drive")).Value.Keys.Single();
        Assert.Equal("the laptop", mine.Name);
        Assert.NotNull(mine.LastUsedAt);
        Assert.Empty((await Run(kit, root, list, "drive")).Value.Keys);
        // another person's key is not there, for an administrator too; a tool token is not ended here
        Assert.Equal("token.unknown", (await Run(kit, root, revoke, made.Id, RevokeOwnKey.Purpose)).Error!.Code);
        var (_, toolId) = await KeyAsync(db, anna.UserId, TokenScope.Tools);
        Assert.Equal("token.unknown", (await Run(kit, anna, revoke, toolId, RevokeOwnKey.Purpose)).Error!.Code);
        Assert.Equal(StepUpRule.NeededCode, (await Run(kit, anna, revoke, made.Id)).Error!.Code);
        Assert.True((await Run(kit, anna, revoke, made.Id, RevokeOwnKey.Purpose)).Ok);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(kit, Basic(made.Token))).Status);
        Assert.Empty((await Run(kit, anna, list, "drive")).Value.Keys);

        var history = await db.ScalarAsync<string>("select string_agg(event || ' ' || coalesce(detail, ''), '; ' order by event) from account_audit where event like 'token.%'");
        Assert.Equal("token.create the laptop (drive, 90 days); token.revoke the laptop", history);
        var everything = await db.ScalarAsync<string>("select string_agg((a.*)::text, ' ') from account_audit a");
        foreach (var secret in new[] { made.Token, SessionTokens.Hash("drive:" + made.Token) })
        {
            Assert.DoesNotContain(secret, everything);
            Assert.DoesNotContain(secret, kit.Logs.All);
        }
    }

    [Fact]
    public async Task Only_a_scope_of_the_app_that_a_person_may_take_and_at_most_ten_of_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var anna = await SessionCaller(kit, await kit.AddPersonAsync("anna", "member"));
        var create = kit.App.Services.GetRequiredService<CreateOwnKey>();
        async Task<string?> Make(string scope, int days = 30) => (await Run(kit, anna, create, new NewOwnKey(scope, "pc", days), CreateOwnKey.Purpose)).Error?.Code;

        Assert.Equal("key.scope_unknown", await Make(TokenScope.Tools));
        Assert.Equal("key.scope_unknown", await Make("nothing"));
        Assert.Equal("key.not_self", await Make("sync"));
        Assert.NotNull(await Make("drive", 366));
        var (old, oldId) = await KeyAsync(db, anna.UserId, "drive");
        await db.ExecAsync("update access_tokens set revoked_at = now() where id = $1", oldId);          // an ended one does not count
        // at once: the limit holds also when many ask together
        var answers = await Task.WhenAll(Enumerable.Range(0, 14).Select(_ => Make("drive")));
        Assert.Equal(AccessTokenStore.OwnLimit, answers.Count(a => a is null));
        Assert.All(answers.Where(a => a is not null), a => Assert.Equal("key.too_many", a));
    }

    [Fact]
    public async Task The_list_of_the_tokens_says_the_scope_in_a_small_word()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db, https: false);          // the page test signs in by the plain cookie
        var anna = await kit.AddPersonAsync("anna", "admin", "en");
        await KeyAsync(db, anna.Id, TokenScope.Tools);
        await KeyAsync(db, anna.Id, "drive");
        var page = StartAppKit.Plain((await kit.VisitAsync("/settings/access-tokens", anna)).Html);
        Assert.Contains("anna · Tools · ", page);
        Assert.Contains("anna · " + Encoding.UTF8.GetString(kit.App.Services.GetRequiredService<Base.Ui.TextCatalog>().For("en", "").Get("tokens.title")) + " · ", page);
    }

    // ---- the declaration ----

    [Fact]
    public void The_methods_of_webdav_and_a_rest_of_the_path_are_listed_only_with_a_scoped_key()
    {
        var plain = new BaseAppOptions("seam", "Seam", typeof(TokenScopeTests).Assembly);
        var drive = plain with { TokenScopes = [new("drive", "x", true, "items.read")] };
        RawDoors.Check(WithDrive(plain));
        foreach (var bad in new RawDoor[]
        {
            new("PROPFIND", "/dav", DoorProof.None), new("MKCOL", "/dav", DoorProof.Bearer), new("GET", "/dav/{**path}", DoorProof.Key), new("GET", "/dav", DoorProof.ScopedKey),
            new("GET", "/dav", DoorProof.ScopedKey, TokenScope.Tools), new("GET", "/dav", DoorProof.ScopedKey, "other"), new("GET", "/dav", DoorProof.None, "drive"),
            new("REPORT", "/dav", DoorProof.ScopedKey, "drive"), new("GET", "/{**path}", DoorProof.ScopedKey, "drive"), new("GET", "/{x}/{**path}", DoorProof.ScopedKey, "drive"),
            new("GET", "/api/{**path}", DoorProof.ScopedKey, "drive"), new("GET", "/api/dav/{**path}", DoorProof.ScopedKey, "drive"), new("GET", "/dav/{**path}/x", DoorProof.ScopedKey, "drive"),
        })
            Assert.Throws<InvalidOperationException>(() => RawDoors.Check(drive with { RawDoors = [bad] }));
        foreach (var name in new[] { TokenScope.Tools, "", "Drive", "a b", "drive\n" })
            Assert.Throws<InvalidOperationException>(() => new TokenScopes([new(name, "x", true, "items.read")]));
        Assert.Throws<InvalidOperationException>(() => new TokenScopes([new("a", "x", true, "items.read"), new("a", "y", true, "items.read")]));
        Assert.Throws<InvalidOperationException>(() => new TokenScopes([new("a", "x", true, " ")]));
        Assert.Throws<InvalidOperationException>(() => new TokenScopes([new("a", "x", true, "items.read") { CallsPerMinute = 0 }]));
        Assert.Equal(1200, new TokenScope("a", "x", true, "items.read").CallsPerMinute);
    }

    // ---- no reader forgets the scope ----

    [Fact]
    public void Every_statement_that_reads_a_token_names_its_scope_and_the_readers_are_the_ones_known()
    {
        var files = Directory.EnumerateFiles(Repo.Path_("src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f))).ToList();
        // the statements: a raw block or a line's string that names the table
        var statements = files.SelectMany(f => Regex.Matches(f.Text, "\"\"\"[\\s\\S]*?\"\"\"|\"(?:\\\\.|[^\"\\\\\\r\\n])*\"").Select(m => (f.Name, Sql: m.Value)))
            .Where(s => Regex.IsMatch(s.Sql, @"\b(from|join|into|update)\s+access_tokens\b")).ToList();
        Assert.True(statements.Count >= 8, "the search finds the statements: " + statements.Count);
        // ending and removing keys reads none for a door: these need no scope
        string[] ending = ["\"delete from access_tokens where coalesce(", "\"update access_tokens t set revoked_at = $2", "$\"update access_tokens set revoked_at = now()", "\"update access_tokens set revoked_at = now()", "\"update access_tokens set last_used_at"];
        var unscoped = statements.Where(s => !Regex.IsMatch(s.Sql, @"\bscope\b") && !ending.Any(e => s.Sql.StartsWith(e, StringComparison.Ordinal) || s.Sql.StartsWith("$" + e, StringComparison.Ordinal))).ToList();
        Assert.True(unscoped.Count == 0, "a statement reads access_tokens without the scope: " + string.Join(" | ", unscoped.Select(s => s.Name + ": " + s.Sql)));
        // who turns a key into a person: a new door is added here, with its scope
        var readers = files.Where(f => Regex.IsMatch(f.Text, @"\.(ReadBearerAsync|ReadKeyAsync)\(|GetRequiredService<TokenCallerReader>|TokenCallerReader \w+[,)]")).Select(f => f.Name).Order().ToArray();
        Assert.Equal(["KeyDoor.cs", "ToolDoor.cs"], readers);
    }
}
