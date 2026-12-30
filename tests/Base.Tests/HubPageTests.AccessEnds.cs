using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The logout token with <c>access_ended</c>: the person's access to the app is over, and with it every session, key, link and connection of theirs (AUTH-14). The app of these tests declares the key scope <c>drive</c> with a door <c>/dav</c> and offers connect.
/// Throwaway values only.
/// </summary>
public partial class HubPageTests
{
    private const string AnnaSub = "sub-anna";

    private sealed class Heard
    {
        public readonly List<Guid> Ended = [];
        public readonly List<(string Origin, int Before, int After)> Grants = [];
        public bool Fail;
    }

    private sealed class Listening(Heard heard) : IAccessEnding
    {
        public async Task EndAsync(SqlTx tx, Guid person, CancellationToken ct)
        {
            if (heard.Fail) throw new InvalidOperationException("the app could not end its own");
            // a write of the app's own in the same transaction: it stays only when the ending commits
            await tx.ExecAsync("insert into user_settings (user_id, key, value) values ($1, 'hook', '1'::jsonb) on conflict (user_id, key) do nothing", ct, person);
            heard.Ended.Add(person);
        }
    }

    private static Task<World> AccessWorldAsync(Heard? heard = null) => World.CreateAsync(
        change: o => o with
        {
            TokenScopes = [new("drive", "tokens.title", SelfService: true, "items.read")],
            RawDoors = [.. o.RawDoors, new RawDoor("PROPFIND", "/dav/{**path}", DoorProof.ScopedKey, "drive")],
            Connect = new ConnectOptions
            {
                Scopes = [new("demo.read", "connect.scope.demo")],
                OnChanged = (_, app, before, after, _) => { heard?.Grants.Add((app.Origin, before.Count, after.Count)); return ValueTask.CompletedTask; },
            },
        },
        map: app => app.MapMethods("/dav/{**path}", ["PROPFIND"], (HttpContext ctx) => KeyDoor.RunAsync(ctx, "drive", (_, caller) => ctx.Response.WriteAsync(caller.Name))),
        services: b =>
        {
            b.Services.AddSingleton(new LiveOptions { Heartbeat = TimeSpan.FromMilliseconds(100) });
            if (heard is not null) b.Services.AddSingleton<IAccessEnding>(new Listening(heard));
        });


    private static string Ended(World w, string? sub = AnnaSub, string? sid = "sid-A", object? claim = null) =>
        w.Hub.LogoutToken(sid, sub, tamper: c => c["access_ended"] = claim ?? true);

    private static async Task<Guid> IdAsync(World w, string name) => await w.Db.ScalarAsync<Guid>("select id from users where name = $1", name);

    /// <summary>A key of the person as a settings page makes it: the clear value, which only this test holds.</summary>
    private static async Task<string> KeyAsync(World w, Guid person, string scope)
    {
        await using var tx = await SqlTx.BeginAsync(w.Db.Data, Ct);
        var made = (await new AccessTokenStore(w.Db.Data).CreateAsync(tx, person, person, "the laptop", 365, false, DateTimeOffset.UtcNow, Ct, scope))!;
        await tx.CommitAsync(Ct);
        return made.Token;
    }

    private static async Task<HttpStatusCode> ToolDoorAsync(World w, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/mcp/v1") { Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        return (await w.Http.SendAsync(request, Ct)).StatusCode;
    }

    private static async Task<HttpStatusCode> DriveAsync(World w, string key)
    {
        var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), "https://localhost/dav/a.txt");
        request.Headers.TryAddWithoutValidation("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("anything:" + key)));
        return (await w.Http.SendAsync(request, Ct)).StatusCode;
    }

    private static async Task<string> ConnectedKeyAsync(World w, string origin, Guid grantedBy)
    {
        var key = ConnectRules.NewKey();
        await w.Db.ExecAsync("insert into connected_apps (id, origin, name, return_uri, scopes, key_hash, granted_by, linked_at) values ($1, $2, $3, $2, '{demo.read}', $4, $5, now())", Ids.New(), origin, origin[8..], ConnectRules.Hash(key), grantedBy);
        return key;
    }

    private static async Task<bool> ConnectedAsync(World w, string key) => await w.Kit.App.Services.GetRequiredService<ConnectedApps>().CheckAsync(key, "demo.read", Ct) is not null;

    /// <summary>A local account with a password and an authenticator that is joined to the hub person <paramref name="sub"/>, with a session of its own sign-in.</summary>
    private static async Task<RealPerson> JoinedAsync(World w, string name, string role, string sub = AnnaSub)
    {
        var person = await w.Kit.AddRealPersonAsync(name, role);
        await w.Db.ExecAsync("update users set hub_sub = $2, hub_linked = true, hub_name = $3, hub_issuer = $4 where id = $1", person.Who.Id, sub, name, w.Hub.Url);
        return person;
    }

    /// <summary>A password sign-in as the pages do it, with the code of the next time step.</summary>
    private static async Task<string?> PasswordSignInAsync(World w, RealPerson person, string name)
    {
        w.Kit.Accounts.NextStep();
        var (response, _) = await w.Kit.SignInAsync(name, TestAccounts.Password, w.Kit.Accounts.Code(person.Secret));
        return StartAppKit.SetCookie(response, StartAppKit.Cookie).Value is { Length: > 0 } session ? session : null;
    }

    private static Task<long> RowsAsync(World w, string table, Guid person, string? and = null) => w.Db.ScalarAsync<long>($"select count(*) from {table} where user_id = $1{and}", person);

    [Fact]
    public async Task Access_ended_ends_every_session_of_the_person_from_the_hub_and_from_the_own_sign_in()
    {
        await using var w = await AccessWorldAsync();
        var anna = await JoinedAsync(w, "anna", "member");
        var hubA = (await w.SignInAsync(AnnaSub, "member", sid: "sid-A")).Session!;
        var hubB = (await w.SignInAsync(AnnaSub, "member", sid: "sid-B")).Session!;
        var local = await PasswordSignInAsync(w, anna, "anna");
        Assert.True(await w.AliveAsync(local!));
        var ben = (await w.SignInAsync("sub-ben", "member", name: "ben", sid: "sid-Z")).Session!;

        Assert.Equal(HttpStatusCode.OK, (await w.BackChannelAsync(Ended(w))).StatusCode);

        foreach (var session in new[] { anna.Who.Token, hubA, hubB, local! }) Assert.False(await w.AliveAsync(session));
        Assert.True(await w.AliveAsync(ben));
        Assert.True(await w.AliveAsync(w.Admin.Token));
        Assert.Equal(1, await w.CountAsync("select count(*) from account_audit where event = 'hub.access_ended'"));
        Assert.Equal(0, await w.CountAsync("select count(*) from account_audit where event = 'hub.logout'"));
    }

    [Fact]
    public async Task Access_ended_ends_the_key_of_the_ai_tools()
    {
        await using var w = await AccessWorldAsync();
        await w.SignInAsync(AnnaSub, "member", sid: "sid-A");
        var key = await KeyAsync(w, await IdAsync(w, "anna"), TokenScope.Tools);
        var other = await KeyAsync(w, w.Admin.Who.Id, TokenScope.Tools);
        Assert.NotEqual(HttpStatusCode.Unauthorized, await ToolDoorAsync(w, key));

        await w.BackChannelAsync(Ended(w));

        Assert.Equal(HttpStatusCode.Unauthorized, await ToolDoorAsync(w, key));
        Assert.NotEqual(HttpStatusCode.Unauthorized, await ToolDoorAsync(w, other));
    }

    [Fact]
    public async Task Access_ended_ends_the_key_of_an_app_s_own_door()
    {
        await using var w = await AccessWorldAsync();
        await w.SignInAsync(AnnaSub, "member", sid: "sid-A");
        var key = await KeyAsync(w, await IdAsync(w, "anna"), "drive");
        var other = await KeyAsync(w, w.Admin.Who.Id, "drive");
        Assert.Equal(HttpStatusCode.OK, await DriveAsync(w, key));

        await w.BackChannelAsync(Ended(w));

        Assert.Equal(HttpStatusCode.Unauthorized, await DriveAsync(w, key));
        Assert.Equal(HttpStatusCode.OK, await DriveAsync(w, other));
    }

    [Fact]
    public async Task Access_ended_takes_back_the_keys_of_the_apps_the_person_connected_and_tells_the_app()
    {
        var heard = new Heard();
        await using var w = await AccessWorldAsync(heard);
        var anna = await JoinedAsync(w, "anna", "admin");
        var hers = await ConnectedKeyAsync(w, "https://hers.example.com", anna.Who.Id);
        var his = await ConnectedKeyAsync(w, "https://his.example.com", w.Admin.Who.Id);
        Assert.True(await ConnectedAsync(w, hers));

        await w.BackChannelAsync(Ended(w));

        Assert.False(await ConnectedAsync(w, hers));
        Assert.True(await ConnectedAsync(w, his));
        Assert.Equal(("https://hers.example.com", 1, 0), Assert.Single(heard.Grants));
        Assert.Contains("hers.example.com", await w.Db.ScalarAsync<string>("select detail from account_audit where event = 'hub.access_ended'"));
    }

    [Fact]
    public async Task Access_ended_ends_share_links_invitations_push_devices_and_everything_that_waits()
    {
        await using var w = await AccessWorldAsync();
        await w.SignInAsync(AnnaSub, "admin", sid: "sid-A");
        var anna = await IdAsync(w, "anna");
        var file = Ids.New();
        await w.Db.ExecAsync("insert into files (id, user_id, name, media_type, size, sha256) values ($1, $2, 'a.txt', 'text/plain', 1, '\\x00')", file, anna);
        await w.Db.ExecAsync("insert into file_links (id, file_id, user_id, token_hash, expires_at) values ($1, $2, $3, '\\x01', now() + interval '7 days')", Ids.New(), file, anna);
        var invited = await w.Kit.Accounts.Users.CreateInvitedAsync("carl", "member", Ct);
        await w.Kit.Accounts.Invites.CreateAsync(invited.Id, "anna", Ct);
        await w.Db.ExecAsync("insert into push_subscriptions (user_id, endpoint, p256dh, auth, label) values ($1, 'https://push.example.com/a', decode(repeat('04', 65), 'hex'), decode(repeat('01', 16), 'hex'), 'phone')", anna);
        await w.Db.ExecAsync("insert into remembered_devices (id, hash, user_id, created_at, expires_at) values ($1, '\\x02', $2, now(), now() + interval '30 days')", Ids.New(), anna);
        await w.Db.ExecAsync("insert into sign_in_steps (hash, user_id, ip, expires_at) values ('\\x03', $1, '192.0.2.7', now() + interval '5 minutes')", anna);
        await w.Db.ExecAsync("insert into connect_codes (hash, origin, name, return_uri, challenge, scopes, user_id, base_url, created_at, expires_at) values ('h', 'https://new.example.com', 'n', 'https://new.example.com/b', 'c', '{demo.read}', $1, 'https://app.example.com', now(), now() + interval '1 minute')", anna);
        await w.Db.ExecAsync("insert into hub_joins (id, token_hash, issuer, sub, sid, role, name, expires_at) values ($1, 't', $2, $3, 'sid-Q', 'member', 'anna', now() + interval '10 minutes')", Ids.New(), w.Hub.Url, AnnaSub);

        await w.BackChannelAsync(Ended(w));

        Assert.Equal(1, await RowsAsync(w, "file_links", anna, " and revoked_at is not null"));
        Assert.Equal(0, await w.CountAsync("select count(*) from invites"));
        foreach (var table in new[] { "push_subscriptions", "remembered_devices", "sign_in_steps", "connect_codes" }) Assert.Equal(0, await RowsAsync(w, table, anna));
        Assert.Equal(0, await w.CountAsync("select count(*) from hub_joins"));
    }

    [Fact]
    public async Task While_access_is_ended_no_password_signs_in_and_a_new_hub_sign_in_brings_the_person_back_with_the_old_keys_still_dead()
    {
        await using var w = await AccessWorldAsync();
        var anna = await JoinedAsync(w, "anna", "member");
        var tools = await KeyAsync(w, anna.Who.Id, TokenScope.Tools);
        var drive = await KeyAsync(w, anna.Who.Id, "drive");
        await w.BackChannelAsync(Ended(w));

        Assert.Null(await PasswordSignInAsync(w, anna, "anna"));
        // a session or a key that would be made now counts neither
        var late = await w.Kit.Accounts.Sessions.CreateAsync(anna.Who.Id, TestAccounts.Ip, "test agent", Ct);
        Assert.False(await w.AliveAsync(late));
        await using (var tx = await SqlTx.BeginAsync(w.Db.Data, Ct))
            Assert.Null(await new AccessTokenStore(w.Db.Data).CreateAsync(tx, w.Admin.Who.Id, anna.Who.Id, "x", 30, false, DateTimeOffset.UtcNow, Ct));

        var again = (await w.SignInAsync(AnnaSub, "member", sid: "sid-C")).Session;
        Assert.NotNull(again);
        Assert.True(await w.AliveAsync(again));
        Assert.NotNull(await PasswordSignInAsync(w, anna, "anna"));
        Assert.Equal(HttpStatusCode.Unauthorized, await ToolDoorAsync(w, tools));
        Assert.Equal(HttpStatusCode.Unauthorized, await DriveAsync(w, drive));
    }

    [Fact]
    public async Task The_last_administrator_keeps_the_password_sign_in_while_sessions_and_keys_end()
    {
        await using var w = await AccessWorldAsync();
        await w.Db.ExecAsync("delete from users where id = $1", w.Admin.Who.Id);
        var root = await JoinedAsync(w, "boss", "admin");
        var drive = await KeyAsync(w, root.Who.Id, "drive");

        await w.BackChannelAsync(Ended(w));

        Assert.False(await w.AliveAsync(root.Who.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await DriveAsync(w, drive));
        var again = await PasswordSignInAsync(w, root, "boss");
        Assert.NotNull(again);
        Assert.True(await w.AliveAsync(again));
    }

    [Fact]
    public async Task Of_two_administrators_the_second_to_end_is_the_one_who_keeps_the_way_in()
    {
        await using var w = await AccessWorldAsync();
        var anna = await JoinedAsync(w, "anna", "admin");
        await w.Db.ExecAsync("update users set hub_sub = 'sub-root', hub_linked = true, hub_name = 'root', hub_issuer = $2 where id = $1", w.Admin.Who.Id, w.Hub.Url);

        await w.BackChannelAsync(Ended(w));
        await w.BackChannelAsync(Ended(w, "sub-root", "sid-R"));

        Assert.Null(await PasswordSignInAsync(w, anna, "anna"));
        Assert.NotNull(await PasswordSignInAsync(w, w.Admin, "root"));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("false")]
    [InlineData("text")]
    [InlineData("form")]
    public async Task A_logout_without_the_claim_in_the_token_stays_the_ordinary_one(string kind)
    {
        await using var w = await AccessWorldAsync();
        var anna = await JoinedAsync(w, "anna", "member");
        var hub = (await w.SignInAsync(AnnaSub, "member", sid: "sid-A")).Session!;
        var drive = await KeyAsync(w, anna.Who.Id, "drive");
        var token = w.Hub.LogoutToken("sid-A", AnnaSub, tamper: c => { if (kind == "false") c["access_ended"] = false; if (kind == "text") c["access_ended"] = "true"; });
        var fields = new List<KeyValuePair<string, string>> { new("logout_token", token) };
        if (kind == "form") fields.Add(new("access_ended", "true"));

        var answer = await w.Http.PostAsync(HubPaths.BackChannelLogout, new FormUrlEncodedContent(fields), Ct);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.False(await w.AliveAsync(hub));                        // the session of that sid ends as ever
        Assert.True(await w.AliveAsync(anna.Who.Token));
        Assert.Equal(HttpStatusCode.OK, await DriveAsync(w, drive));
        Assert.NotNull(await PasswordSignInAsync(w, anna, "anna"));
    }

    [Fact]
    public async Task A_claim_in_a_forged_or_unsigned_token_does_nothing()
    {
        await using var w = await AccessWorldAsync();
        var anna = await JoinedAsync(w, "anna", "member");
        var drive = await KeyAsync(w, anna.Who.Id, "drive");
        var good = Ended(w);
        var unsigned = good[..(good.LastIndexOf('.') + 1)];
        foreach (var forged in new[] { w.Hub.LogoutToken("sid-A", AnnaSub, tamper: c => c["access_ended"] = true, signWith: w.Hub.OtherKey), unsigned })
            Assert.Equal(HttpStatusCode.BadRequest, (await w.BackChannelAsync(forged)).StatusCode);
        Assert.True(await w.AliveAsync(anna.Who.Token));
        Assert.Equal(HttpStatusCode.OK, await DriveAsync(w, drive));
    }

    [Fact]
    public async Task A_live_stream_of_the_person_closes_when_the_access_ends()
    {
        await using var w = await AccessWorldAsync();
        await w.SignInAsync(AnnaSub, "member", sid: "sid-0");
        var session = (await w.SignInAsync(AnnaSub, "member", sid: "sid-A")).Session!;
        using var response = await w.Http.SendAsync(w.Kit.Get(NotifyHost.Stream, session), HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var lines = new StreamReader(await response.Content.ReadAsStreamAsync(Ct));
        Assert.Equal(": ready", await lines.ReadLineAsync(Ct));

        await w.BackChannelAsync(Ended(w, sid: "sid-0"));        // the sid of another session: the access is over all the same

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        // the stream ends by itself (heartbeats may still be in it); without the look at the session it would run its whole 15 minutes
        await lines.ReadToEndAsync(timeout.Token);
    }

    [Fact]
    public async Task The_app_s_hook_runs_in_the_same_transaction_and_a_hook_that_fails_undoes_everything()
    {
        var heard = new Heard { Fail = true };
        await using var w = await AccessWorldAsync(heard);
        var anna = await JoinedAsync(w, "anna", "member");
        var drive = await KeyAsync(w, anna.Who.Id, "drive");
        var token = Ended(w);

        Assert.Equal(HttpStatusCode.InternalServerError, (await w.BackChannelAsync(token)).StatusCode);
        Assert.True(await w.AliveAsync(anna.Who.Token));
        Assert.Equal(HttpStatusCode.OK, await DriveAsync(w, drive));
        Assert.Equal(0, await w.CountAsync("select count(*) from users where hub_ended_at is not null"));

        // the hub sends the same token again: it was not used up by the failure
        heard.Fail = false;
        Assert.Equal(HttpStatusCode.OK, (await w.BackChannelAsync(token)).StatusCode);
        Assert.Equal(anna.Who.Id, Assert.Single(heard.Ended));
        Assert.Equal(1, await RowsAsync(w, "user_settings", anna.Who.Id, " and key = 'hook'"));
        Assert.Equal(HttpStatusCode.Unauthorized, await DriveAsync(w, drive));
        Assert.Equal(HttpStatusCode.BadRequest, (await w.BackChannelAsync(token)).StatusCode);
    }

    [Theory]
    [InlineData("block")]
    [InlineData("delete")]
    public async Task A_block_and_a_delete_in_the_app_end_keys_links_and_connections_for_good(string what)
    {
        var heard = new Heard();
        await using var w = await AccessWorldAsync(heard);
        var anna = await w.Kit.AddRealPersonAsync("anna", "admin");
        var tools = await KeyAsync(w, anna.Who.Id, TokenScope.Tools);
        var drive = await KeyAsync(w, anna.Who.Id, "drive");
        var app = await ConnectedKeyAsync(w, "https://hers.example.com", anna.Who.Id);
        await w.Kit.Accounts.Invites.CreateAsync((await w.Kit.Accounts.Users.CreateInvitedAsync("carl", "member", Ct)).Id, "anna", Ct);
        var people = w.Kit.App.Services.GetRequiredService<PeopleService>();
        var admin = await w.Kit.Accounts.WhoAsync(w.Admin.Who.Token);

        if (what == "block")
        {
            Assert.True((await people.SetBlockedAsync(admin, anna.Who.Id, true, TestAccounts.Ip, Ct)).Ok);
            Assert.True((await people.SetBlockedAsync(admin, anna.Who.Id, false, TestAccounts.Ip, Ct)).Ok);     // unblocking brings nothing back
        }
        else Assert.True((await people.DeleteAsync(TestAccounts.AsCaller(admin), anna.Who.Id, TestAccounts.Ip, Ct)).Ok);

        Assert.False(await w.AliveAsync(anna.Who.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await ToolDoorAsync(w, tools));
        Assert.Equal(HttpStatusCode.Unauthorized, await DriveAsync(w, drive));
        Assert.False(await ConnectedAsync(w, app));
        Assert.Equal(0, await w.CountAsync("select count(*) from invites"));
        Assert.Equal(anna.Who.Id, Assert.Single(heard.Ended));
    }
}
