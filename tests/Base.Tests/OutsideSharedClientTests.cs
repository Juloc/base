using System.Net;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// TWO apps on the ONE Google client of the hub (decision 892), each with its own database, both linked to the small hub of the tests, Google played by <see cref="TestGoogle"/>: nothing done in one app ends the access of the other, a connect goes
/// through the hub's one return address, and ending the whole grant is the hub's own order.
/// </summary>
public class OutsideSharedClientTests
{
    private const string ScopeA = "https://scope.example/a", ScopeB = "https://scope.example/b";
    private const string HubId = TestGoogleHub.ClientId, OwnId = "own-client.example", OwnSecret = "OWN-CLIENT-SECRET-VALUE";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OutsideProviderInput Google = new("google");

    private sealed class App : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestGoogle Provider;
        public required TestGoogleHub Hub;
        public required TestPerson Anna, Ben;
        public required Hook Asked;
        public ManualTime Clock => Kit.Accounts.Clock;
        public T Svc<T>() where T : notnull => Kit.App.Services.GetRequiredService<T>();
        public OutsideStore Store => Svc<OutsideStore>();

        public static async Task<App> CreateAsync(TestGoogle provider, TestGoogleHub hub, string origin, bool linked = true)
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var asked = new Hook();
            async Task<OutsideIdentity?> Who(OutsideAccountRequest r, CancellationToken ct)
            {
                if (asked.Run is { } run) await run();          // something that happens between the exchange and the save
                return provider.AccountOf(r.AccessToken) is { Length: > 0 } a ? new OutsideIdentity(a) : null;
            }
            var kit = await StartAppKit.StartAsync(db,
                options: o => o with { Outside = new OutsideOptions([OutsideProviders.Google([ScopeA, ScopeB], "/settings/google", Who, "items.write")]) },
                configure: b => b.Services.AddSingleton(new OutsideHttp(new HttpClient(provider, disposeHandler: false))));
            kit.UseOrigin(origin);
            var app = new App { Db = db, Kit = kit, Provider = provider, Hub = hub, Asked = asked, Anna = await kit.AddPersonAsync("anna", "admin", "en"), Ben = await kit.AddPersonAsync("ben", "member", "en") };
            if (linked) await app.LinkAsync();
            return app;
        }

        /// <summary>This app holds the hub's key as a connect makes it, with the right <c>google</c>.</summary>
        public async Task LinkAsync(params string[] scopes)
        {
            var address = Hub.PublicUrl ?? Hub.Url;
            await Svc<HubSettingsStore>().SaveAsync(address, TestGoogleHub.SignInClient, "app-secret-0000", false, Ct);          // the hub the app signs in with: whose tokens its doors take
            await Svc<HubKeyStore>().SaveAsync(address, Hub.PublicUrl is null ? null : Hub.Url, TestGoogleHub.Key, Ct);
            await using var tx = await SqlTx.BeginAsync(Svc<DataSources>().Write, Ct);
            await Svc<AppConnectionStore>().SaveAsync(tx, address, "hub", "Test Hub", address, null, scopes.Length > 0 ? scopes : ["signin", "google"], "app-1", null, null, null, ConnectRules.Hash(TestGoogleHub.Key), null, null, Ct);
            await tx.CommitAsync(Ct);
        }

        public async Task<Result<TOut>> RunAsync<TIn, TOut>(TestPerson who, Service<TIn, TOut> service, TIn input)
        {
            await using var scope = Kit.App.Services.CreateAsyncScope();
            var rs = scope.ServiceProvider.GetRequiredService<RequestScope>();
            rs.Enter();
            rs.SetClient(new ClientInfo(TestAccounts.Ip, "test agent"));
            await rs.ResolveCallerAsync(who.Token, Ct);
            if (service.Info.StepUp is { } purpose) rs.ConfirmByButton(purpose);
            return await rs.Run(service, input, Ct);
        }

        /// <summary>The connect button of the app's page: the answer of the door.</summary>
        public Task<HttpResponseMessage> PostConnectAsync(TestPerson who) => Kit.Client.SendAsync(Kit.Post("/outside/google/connect", who, who.FormToken, []), Ct);

        /// <summary>The way to Google and back: the button, the consent for <paramref name="account"/>, and the callback with the cookie of this browser. Returns the address the browser was sent to.</summary>
        public async Task<Uri> GoAndComeBackAsync(TestPerson who, string account)
        {
            var res = await PostConnectAsync(who);
            var auth = OutsideDoorTests.World.GoneOn(res, await res.Content.ReadAsStringAsync(Ct));
            var state = System.Web.HttpUtility.ParseQueryString(auth.Query)["state"]!;
            var cookie = StartAppKit.SetCookie(res, OutsideDoorTests.FlowCookie).Value!;
            var back = await Kit.Client.SendAsync(Kit.Get($"/outside/google/callback?code={Provider.Consent(auth, account)}&state={state}", null, null, OutsideDoorTests.FlowCookie + "=" + cookie), Ct);
            Assert.Contains("result=ready", await back.Content.ReadAsStringAsync(Ct));
            return auth;
        }

        public Task<Result<OutsideConnected>> FinishAsync(TestPerson who) => RunAsync(who, Svc<FinishOutsideConnect>(), Google);

        public async Task<Result<OutsideConnected>> ConnectAsync(TestPerson who, string account)
        {
            await GoAndComeBackAsync(who, account);
            return await FinishAsync(who);
        }

        /// <summary>Whether the person's access still works: the access token runs out and a new one is fetched from Google.</summary>
        public async Task<bool> WorksAsync(TestPerson who)
        {
            Clock.Advance(TimeSpan.FromHours(2));
            return await Svc<OutsideTokens>().AccessTokenAsync(who.Id, "google", Ct) is not null;
        }

        /// <summary>This app has a client of its own.</summary>
        public Task OwnClientAsync(string id = OwnId) => Store.SetClientAsync("google", id, OwnSecret, Ct);

        public async Task<bool> DisconnectAsync(TestPerson who) => (await RunAsync(who, Svc<DisconnectOutside>(), Google)).Ok;

        public Task<long> Count(string sql, params object?[] args) => Db.ScalarAsync<long>(sql, args);

        public async ValueTask DisposeAsync()
        {
            await Kit.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    private sealed class Hook { public Func<Task>? Run; }

    /// <summary>Two apps, one hub, one Google.</summary>
    private sealed class World : IAsyncDisposable
    {
        public required TestGoogle Provider;
        public required TestGoogleHub Hub;
        public required App A, B;

        /// <param name="publicUrl">The hub's address as people know it, when the apps call it at another one.</param>
        /// <param name="linkA">false: app A is not linked to the hub yet, so it holds no copy of the hub's client.</param>
        public static async Task<World> CreateAsync(string? publicUrl = null, bool linkA = true)
        {
            var provider = new TestGoogle();
            var hub = await TestGoogleHub.StartAsync();
            hub.PublicUrl = publicUrl;
            return new World { Provider = provider, Hub = hub, A = await App.CreateAsync(provider, hub, "http://localhost:8081", linkA), B = await App.CreateAsync(provider, hub, "http://localhost:8082") };
        }

        /// <summary>The same person, the same Google account, connected in both apps: at Google that is ONE grant.</summary>
        public async Task ConnectBothAsync(string account = "acc")
        {
            Assert.True((await A.ConnectAsync(A.Anna, account)).Ok);
            Assert.True((await B.ConnectAsync(B.Anna, account)).Ok);
        }

        /// <summary>What must hold after anything app A did: Google heard of no revoke, nothing waits in A's queue, and B still works.</summary>
        public async Task NothingEndedAsync(string account = "acc")
        {
            A.Clock.Advance(TimeSpan.FromHours(2));
            await A.Svc<OutsideRevoker>().RunDueAsync(Ct);
            Assert.Empty(Provider.RevokeCalls);
            Assert.Equal(0, await A.Count("select count(*) from outside_revoke_queue"));
            Assert.True(Provider.Alive(HubId, account));
            Assert.True(await B.WorksAsync(B.Anna));
        }

        public async ValueTask DisposeAsync()
        {
            await A.DisposeAsync();
            await B.DisposeAsync();
            await Hub.DisposeAsync();
        }
    }

    // ---- a connect with the hub's client ----

    [Fact]
    public async Task A_connect_with_the_hubs_client_is_saved_and_refreshed_and_nothing_is_revoked()
    {
        await using var w = await World.CreateAsync();
        var done = await w.A.ConnectAsync(w.A.Anna, "acc");
        Assert.True(done.Ok, done.Error?.Code);
        Assert.Equal(HubId, await w.A.Db.ScalarAsync<string>("select client_id from outside_accounts"));
        // the refresh keeps what Google gave (and again, so the first one was really kept)
        Assert.True(await w.A.WorksAsync(w.A.Anna));
        Assert.True(await w.A.WorksAsync(w.A.Anna));
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    // ---- nothing done in one app ends the other app's access ----

    [Fact]
    public async Task A_disconnect_forgets_only_this_app()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectBothAsync();
        Assert.True((await w.A.RunAsync(w.A.Anna, w.A.Svc<DisconnectOutside>(), Google)).Ok);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        await w.NothingEndedAsync();
    }

    [Theory]
    [InlineData(ScopeA)]                                                                // fewer than asked
    [InlineData(ScopeA + " " + ScopeB + " https://scope.example/more")]                // more than asked
    public async Task A_grant_with_other_scopes_is_refused_and_not_revoked(string granted)
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        w.Provider.GrantedScope = granted;
        var refused = await w.A.ConnectAsync(w.A.Anna, "acc");
        Assert.Equal("outside.scope", refused.Error!.Code);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        w.Provider.GrantedScope = null;
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task A_grant_of_an_unknown_account_is_refused_and_not_revoked_and_one_of_a_client_that_went_meanwhile_too()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        Assert.Equal("outside.account_unknown", (await w.A.ConnectAsync(w.A.Anna, "")).Error!.Code);
        // the right is taken back between the exchange and the save: nothing is saved
        await w.A.GoAndComeBackAsync(w.A.Anna, "acc");
        w.A.Asked.Run = () => w.A.Store.RemoveHubClientAsync("google", Ct);
        Assert.Equal("outside.no_client", (await w.A.FinishAsync(w.A.Anna)).Error!.Code);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task Another_account_for_the_same_person_forgets_the_old_one_without_a_revoke()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectBothAsync();
        var second = await w.A.ConnectAsync(w.A.Anna, "acc-two");
        Assert.True(second.Value.Switched);
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task A_change_and_a_removal_of_the_client_revoke_nothing_of_the_hubs_grant()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectBothAsync();
        await w.A.OwnClientAsync();                                                     // a change: an own client over the hub's
        Assert.False(await w.A.WorksAsync(w.A.Anna));                                   // the person connects again
        await w.NothingEndedAsync();
        Assert.True((await w.A.RunAsync(w.A.Anna, w.A.Svc<RemoveOutsideClient>(), Google)).Ok);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task The_right_taken_back_drops_the_copy_and_a_disconnect_still_revokes_nothing()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectBothAsync();
        await w.A.LinkAsync("signin");
        Assert.False(await w.A.WorksAsync(w.A.Anna));                                   // no client here any more: the copy is dropped
        Assert.Equal(0, await w.A.Count("select count(*) from outside_clients"));
        Assert.True(await w.A.DisconnectAsync(w.A.Anna));
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task A_refresh_that_crosses_the_end_of_the_copy_queues_nothing()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectBothAsync();
        w.Provider.DuringRefresh = () => w.A.Store.RemoveHubClientAsync("google", Ct);
        await w.A.WorksAsync(w.A.Anna);
        w.Provider.DuringRefresh = null;
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task A_person_deleted_in_the_app_leaves_the_grant_alone()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc")).Ok);
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        Assert.Equal(1, await w.A.Kit.Accounts.Users.DeleteAsync(w.A.Ben.Id, Ct));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        await w.NothingEndedAsync();
    }

    [Theory]
    [InlineData("disconnect")]
    [InlineData("switch")]
    [InlineData("remove")]
    [InlineData("delete")]
    public async Task An_own_client_that_is_the_hubs_client_is_not_revoked_either(string moment)
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.OwnClientAsync(HubId);                                                // the administrator typed the very client of the hub in by hand
        Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc")).Ok);
        // as a connection made before this version has it: not marked, only the client id says whose it is
        await w.A.Db.ExecAsync("update outside_accounts set hub_client = false, client_id = null");
        if (moment == "disconnect") Assert.True(await w.A.DisconnectAsync(w.A.Ben));
        else if (moment == "switch") Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc-two")).Value.Switched);
        else if (moment == "remove") Assert.True((await w.A.RunAsync(w.A.Anna, w.A.Svc<RemoveOutsideClient>(), Google)).Ok);
        else Assert.Equal(1, await w.A.Kit.Accounts.Users.DeleteAsync(w.A.Ben.Id, Ct));
        await w.NothingEndedAsync();
    }

    [Theory]
    [InlineData("disconnect")]
    [InlineData("refused")]
    [InlineData("switch")]
    [InlineData("remove")]
    [InlineData("delete")]
    public async Task An_own_client_that_is_another_one_is_revoked_as_before(string moment)
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.OwnClientAsync();
        if (moment == "refused")
        {
            w.Provider.GrantedScope = ScopeA;
            Assert.Equal("outside.scope", (await w.A.ConnectAsync(w.A.Ben, "acc")).Error!.Code);
            w.Provider.GrantedScope = null;
        }
        else Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc")).Ok);
        if (moment == "disconnect") Assert.True(await w.A.DisconnectAsync(w.A.Ben));
        if (moment == "switch") Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc-two")).Value.Switched);
        if (moment == "remove") Assert.True((await w.A.RunAsync(w.A.Anna, w.A.Svc<RemoveOutsideClient>(), Google)).Ok);
        if (moment == "delete") Assert.Equal(1, await w.A.Kit.Accounts.Users.DeleteAsync(w.A.Ben.Id, Ct));
        w.A.Clock.Advance(TimeSpan.FromHours(2));
        await w.A.Svc<OutsideRevoker>().RunDueAsync(Ct);
        Assert.NotEmpty(w.Provider.RevokeCalls);
        Assert.False(w.Provider.Alive(OwnId, "acc"));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
        Assert.True(await w.B.WorksAsync(w.B.Anna));                                    // another client: another grant
    }

    // ---- the one return address ----

    [Fact]
    public async Task The_start_is_registered_at_the_hub_and_Google_and_the_exchange_get_the_hubs_address()
    {
        await using var w = await World.CreateAsync();
        var auth = await w.A.GoAndComeBackAsync(w.A.Anna, "acc");
        var q = System.Web.HttpUtility.ParseQueryString(auth.Query);
        Assert.Equal(w.Hub.Url + "/outside/google/callback", q["redirect_uri"]);
        Assert.Equal("false", q["include_granted_scopes"]);
        var registered = Assert.Single(w.Hub.Returns);
        Assert.Equal("Bearer " + TestGoogleHub.Key, registered.Authorization);
        using var body = System.Text.Json.JsonDocument.Parse(registered.Body);
        Assert.Equal("http://localhost:8081", body.RootElement.GetProperty("origin").GetString());
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(q["state"]!))), body.RootElement.GetProperty("state").GetString());
        Assert.True((await w.A.FinishAsync(w.A.Anna)).Ok);
        Assert.Equal(w.Hub.Url + "/outside/google/callback", Assert.Single(w.Provider.ExchangedRedirects));
    }

    [Fact]
    public async Task An_app_with_its_own_client_registers_nothing_and_keeps_its_own_address()
    {
        await using var w = await World.CreateAsync();
        await w.A.OwnClientAsync();
        var auth = await w.A.GoAndComeBackAsync(w.A.Anna, "acc");
        Assert.Equal("http://localhost:8081/outside/google/callback", System.Web.HttpUtility.ParseQueryString(auth.Query)["redirect_uri"]);
        Assert.True((await w.A.FinishAsync(w.A.Anna)).Ok);
        Assert.Empty(w.Hub.Returns);
    }

    [Theory]
    [InlineData("400")]
    [InlineData("401")]
    [InlineData("403")]
    [InlineData("404")]
    [InlineData("409")]
    [InlineData("429")]
    [InlineData("500")]
    [InlineData("redirect")]
    [InlineData("timeout")]
    [InlineData("down")]
    [InlineData("shape")]
    [InlineData("other path")]
    [InlineData("http")]
    [InlineData("other host")]
    public async Task A_start_the_hub_does_not_take_sends_nobody_to_Google(string how)
    {
        await using var w = await World.CreateAsync("https://hub.example.com");          // what people know; the app calls the hub inside its own network
        Assert.NotNull(await w.A.Svc<OutsideClientResolver>().ResolveAsync("google", Ct));          // the app holds the client, so only the start can fail
        IResult With(string address) => Results.Json(new { redirectUri = address, expiresIn = 600 });
        w.Hub.ReturnAnswer = how switch
        {
            "400" or "401" or "403" or "404" or "409" or "429" or "500" => _ => Results.Json(new { error = "x" }, statusCode: int.Parse(how, System.Globalization.CultureInfo.InvariantCulture)),
            "redirect" => _ => Results.Redirect("/elsewhere", preserveMethod: true),
            "shape" => _ => Results.Text("not json"),
            "other path" => _ => With("https://hub.example.com/other/callback"),
            "http" => _ => With("http://hub.example.com/outside/google/callback"),
            "other host" => _ => With("https://evil.example.com/outside/google/callback"),
            _ => null,
        };
        if (how == "timeout") { w.A.Svc<OutsideHubClient>().Timeout = TimeSpan.FromMilliseconds(300); w.Hub.ReturnDelay = TimeSpan.FromSeconds(5); }
        if (how == "down") await w.Hub.StopAsync();

        var res = await w.A.PostConnectAsync(w.A.Anna);
        var html = await res.Content.ReadAsStringAsync(Ct);
        var to = OutsideDoorTests.World.GoneOn(res, html);
        Assert.Equal("localhost", to.Host);                              // back into the app, never to Google and never with the app's own address
        Assert.Equal("/settings/google?outside=google&result=failed", to.PathAndQuery);
        Assert.DoesNotContain("accounts.google.com", html);
        Assert.Equal("err.outside.hub_unreachable", StartAppKit.SetCookie(res, "startapp_hint").Value);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_flows"));
        Assert.Equal(0, w.Hub.Elsewhere);
        // the next page says it in words
        var page = await w.A.Kit.Client.SendAsync(w.A.Kit.Get("/settings/outside", w.A.Anna.Token, null, "startapp_hint=err.outside.hub_unreachable"), Ct);
        Assert.Contains("JulOS cannot be reached", await page.Content.ReadAsStringAsync(Ct));
    }

    // ---- ending the whole grant is the hub's order ----

    private sealed record GrantAnswer(HttpStatusCode Status, string Body, string? Cache);

    private static async Task<GrantAnswer> PostGrantAsync(App app, string? token, string path = HubPaths.GoogleGrant, string field = "token")
    {
        var res = await app.Kit.Client.PostAsync(path, new FormUrlEncodedContent(token is null ? [] : [new KeyValuePair<string, string>(field, token)]), Ct);
        return new(res.StatusCode, await res.Content.ReadAsStringAsync(Ct), res.Headers.CacheControl?.ToString());
    }

    private static async Task<string> OrderAsync(World w, App app, string action, string sub = "sub-anna")
    {
        var answer = await PostGrantAsync(app, w.Hub.GrantToken(action, sub, app.Clock.GetUtcNow()));
        Assert.Equal((HttpStatusCode.OK, "no-store"), (answer.Status, answer.Cache));
        return answer.Body;
    }

    private static Task HubPersonAsync(App app, TestPerson who, string sub) => app.Db.ExecAsync("update users set hub_sub = $2 where id = $1", who.Id, sub);

    [Fact]
    public async Task The_hubs_order_names_the_connection_and_ends_the_grant_for_all_apps()
    {
        await using var w = await World.CreateAsync();
        await HubPersonAsync(w.A, w.A.Anna, "sub-anna");
        await HubPersonAsync(w.B, w.B.Anna, "sub-anna");
        Assert.Equal("{\"connected\":false}", await OrderAsync(w, w.A, "status"));
        await w.ConnectBothAsync();
        Assert.Equal("{\"connected\":true}", await OrderAsync(w, w.A, "status"));
        Assert.Equal("{\"connected\":false}", await OrderAsync(w, w.A, "status", "sub-nobody"));
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, w.A, "revoke", "sub-nobody"));
        Assert.Empty(w.Provider.RevokeCalls);

        Assert.Equal("{\"revoked\":true}", await OrderAsync(w, w.A, "revoke"));
        Assert.Single(w.Provider.RevokeCalls);
        Assert.False(w.Provider.Alive(HubId, "acc"));                                  // the first good answer ends the grant for all
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
        Assert.Equal("{\"connected\":false}", await OrderAsync(w, w.A, "status"));
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, w.A, "revoke"));        // nothing left
        await OrderAsync(w, w.B, "revoke");                                             // the other app only tidies up
        Assert.Equal(0, await w.B.Count("select count(*) from outside_accounts"));
    }

    [Fact]
    public async Task A_revoke_that_Google_does_not_answer_is_kept_and_tried_again()
    {
        await using var w = await World.CreateAsync();
        await HubPersonAsync(w.A, w.A.Anna, "sub-anna");
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        w.Provider.FailRevoke = 503;
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, w.A, "revoke"));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts"));
        Assert.Equal(1, await w.A.Count("select count(*) from outside_revoke_queue where by_hub"));
        // the hub's own order is sent without asking whose client it is, also when the hub cannot be asked
        await w.A.Store.RemoveHubClientAsync("google", Ct);
        w.Hub.Answer = (_, _) => Results.Json(new { error = "x" }, statusCode: 500);
        w.Provider.FailRevoke = null;
        w.A.Clock.Advance(TimeSpan.FromMinutes(2));
        await w.A.Svc<OutsideRevoker>().RunDueAsync(Ct);
        Assert.False(w.Provider.Alive(HubId, "acc"));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task A_connection_on_the_apps_own_client_is_not_the_hubs_and_stays()
    {
        await using var w = await World.CreateAsync();
        await HubPersonAsync(w.A, w.A.Anna, "sub-anna");
        await w.A.OwnClientAsync();
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        Assert.Equal("{\"connected\":false}", await OrderAsync(w, w.A, "status"));
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, w.A, "revoke"));
        Assert.Equal(1, await w.A.Count("select count(*) from outside_accounts"));
        Assert.Empty(w.Provider.RevokeCalls);
    }

    [Fact]
    public async Task A_token_that_is_not_exactly_the_hubs_order_is_a_400_and_ends_nothing()
    {
        await using var w = await World.CreateAsync();
        await HubPersonAsync(w.A, w.A.Anna, "sub-anna");
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        var now = w.A.Clock.GetUtcNow();
        string T(Action<Dictionary<string, object>>? tamper = null, string typ = "google-grant+jwt", System.Security.Cryptography.ECDsa? key = null) => w.Hub.GrantToken("revoke", "sub-anna", now, tamper, typ, key);
        var logout = T(c =>
        {
            c["events"] = new Dictionary<string, object> { [HubTokens.LogoutEvent] = new Dictionary<string, object>() };
            c.Remove("action");
        }, "logout+jwt");
        var bad = new (string Why, string? Token)[]
        {
            ("nothing", null), ("not a token", "abc"), ("typ JWT", T(typ: "JWT")), ("typ of a statement", T(typ: "tool+jwt")), ("a logout token", logout),
            ("another key", T(key: w.Hub.OtherKey)), ("another audience", T(c => c["aud"] = "another-app")), ("another issuer", T(c => c["iss"] = "http://127.0.0.1:1")),
            ("expired", T(c => { c["iat"] = now.ToUnixTimeSeconds() - 600; c["exp"] = now.ToUnixTimeSeconds() - 480; })),
            ("lives too long", T(c => c["exp"] = now.ToUnixTimeSeconds() + 121)), ("from the future", T(c => { c["iat"] = now.ToUnixTimeSeconds() + 600; c["exp"] = now.ToUnixTimeSeconds() + 660; })),
            ("no iat", T(c => c.Remove("iat"))), ("no jti", T(c => c.Remove("jti"))), ("no sub", T(c => c.Remove("sub"))), ("no action", T(c => c.Remove("action"))), ("another action", T(c => c["action"] = "delete")),
        };
        foreach (var (why, token) in bad)
        {
            var answer = await PostGrantAsync(w.A, token);
            Assert.True(answer.Status == HttpStatusCode.BadRequest, why + ": " + answer.Status);
            Assert.Equal("no-store", answer.Cache);
        }
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(1, await w.A.Count("select count(*) from outside_accounts"));

        // the order works once, and it is no logout token
        var once = w.Hub.GrantToken("status", "sub-anna", now);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostGrantAsync(w.A, once, HubPaths.BackChannelLogout, "logout_token")).Status);
        Assert.Equal(HttpStatusCode.OK, (await PostGrantAsync(w.A, once)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostGrantAsync(w.A, once)).Status);
        var withEvent = T(c => c["events"] = new Dictionary<string, object> { [HubTokens.LogoutEvent] = new Dictionary<string, object>() });
        Assert.Equal(HttpStatusCode.BadRequest, (await PostGrantAsync(w.A, withEvent, HubPaths.BackChannelLogout, "logout_token")).Status);
        Assert.Equal(1, await w.A.Count("select count(*) from sessions where user_id = $1", w.A.Anna.Id));
    }

    // ---- the queue asks before it sends ----

    /// <summary>App A has a connection on an own client, made before it was linked to the hub: no copy of the hub's client was stored when it was made.</summary>
    private static async Task<World> ConnectedBeforeTheLinkAsync(string ownId)
    {
        var w = await World.CreateAsync(linkA: false);
        await w.A.OwnClientAsync(ownId);
        Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc")).Ok);
        return w;
    }

    private static async Task WorkQueueAsync(App app)
    {
        app.Clock.Advance(TimeSpan.FromHours(2));
        await app.Svc<OutsideRevoker>().RunDueAsync(Ct);
    }

    private static async Task DeleteBenAsync(App app) => Assert.Equal(1, await app.Kit.Accounts.Users.DeleteAsync(app.Ben.Id, Ct));

    [Fact]
    public async Task A_token_on_the_hubs_client_that_was_queued_without_a_copy_is_dropped_unsent()
    {
        await using var w = await ConnectedBeforeTheLinkAsync(HubId);
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.LinkAsync();
        Assert.Equal(0, await w.A.Count("select count(*) from outside_clients where provider = 'google-hub'"));
        await DeleteBenAsync(w.A);
        Assert.Equal(1, await w.A.Count("select count(*) from outside_revoke_queue where client_id = $1 and not by_hub", HubId));
        await w.NothingEndedAsync();                                                    // the worker learns the hub's client and drops the row
    }

    [Theory]
    [InlineData(HubId)]
    [InlineData(OwnId)]
    public async Task While_the_hubs_client_is_not_known_nothing_is_sent_and_no_try_is_counted(string ownId)
    {
        await using var w = await ConnectedBeforeTheLinkAsync(ownId);
        await w.A.LinkAsync();
        w.Hub.Answer = (_, _) => Results.Json(new { error = "x" }, statusCode: 500);
        await DeleteBenAsync(w.A);
        for (var i = 0; i < 3; i++) await WorkQueueAsync(w.A);
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(1, await w.A.Count("select count(*) from outside_revoke_queue where attempts = 0"));

        w.Hub.Answer = null;
        await WorkQueueAsync(w.A);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
        if (ownId == HubId) { Assert.Empty(w.Provider.RevokeCalls); Assert.True(w.Provider.Alive(HubId, "acc")); }
        else { Assert.Single(w.Provider.RevokeCalls); Assert.False(w.Provider.Alive(OwnId, "acc")); }
    }

    [Fact]
    public async Task A_row_without_a_client_where_no_own_client_is_stored_is_dropped_unsent()
    {
        await using var w = await World.CreateAsync();
        Assert.NotNull(await w.A.Svc<OutsideClientResolver>().HubClientAsync("google", Ct));
        await w.A.Store.QueueRevokeAsync(w.A.Ben.Id, "google", "a-token-queued-without-a-client", ct: Ct);
        await WorkQueueAsync(w.A);
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task The_row_is_compared_with_the_copy_just_given_and_not_read_a_second_time()
    {
        await using var w = await World.CreateAsync();
        Assert.NotNull(await w.A.Svc<OutsideClientResolver>().HubClientAsync("google", Ct));
        // stands for a copy that goes between the two reads: a second look in the database finds nothing
        await w.A.Db.ExecAsync("create or replace function outside_is_hub_client(p_provider text, p_client text) returns boolean language sql stable as 'select false'");
        await w.A.Store.QueueRevokeAsync(w.A.Ben.Id, "google", "a-token-of-the-hubs-client", null, HubId, Ct);
        await WorkQueueAsync(w.A);
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task A_hub_that_says_it_has_no_Google_client_keeps_nothing_waiting()
    {
        await using var w = await ConnectedBeforeTheLinkAsync(OwnId);
        await w.A.LinkAsync();
        w.Hub.Answer = (_, _) => Results.Json(new { error = "not_set" }, statusCode: 404);
        await DeleteBenAsync(w.A);
        await WorkQueueAsync(w.A);
        Assert.Single(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task Without_the_right_at_a_hub_a_queued_token_is_sent_as_before()
    {
        await using var w = await ConnectedBeforeTheLinkAsync(HubId);
        await w.A.LinkAsync("signin");
        await DeleteBenAsync(w.A);
        await WorkQueueAsync(w.A);
        Assert.Single(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task Once_the_hubs_client_is_learned_the_connection_stays_protected_when_the_copy_goes()
    {
        await using var w = await ConnectedBeforeTheLinkAsync(HubId);
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.LinkAsync();
        Assert.Equal(0, await w.A.Count("select count(*) from outside_accounts where hub_client"));
        Assert.NotNull(await w.A.Svc<OutsideClientResolver>().HubClientAsync("google", Ct));
        Assert.Equal(1, await w.A.Count("select count(*) from outside_accounts where hub_client"));
        await w.A.LinkAsync("signin");                                                  // the right is taken back, the copy goes
        Assert.Null(await w.A.Svc<OutsideClientResolver>().HubClientAsync("google", Ct));
        Assert.Equal(0, await w.A.Count("select count(*) from outside_clients where provider = 'google-hub'"));
        Assert.True(await w.A.DisconnectAsync(w.A.Ben));
        await w.NothingEndedAsync();
    }

    // ---- moving an app from its own client to the hub's ----

    private const string ClientsPage = "/settings/outside";

    private static async Task<string> ClientsPageAsync(App app) => await (await app.Kit.Client.SendAsync(app.Kit.Get(ClientsPage, app.Anna.Token), Ct)).Content.ReadAsStringAsync(Ct);

    private static Task<HttpResponseMessage> PressUseHubAsync(App app, TestPerson who) =>
        app.Kit.Client.SendAsync(app.Kit.Post(ClientsPage, who, who.FormToken, [new("do", "hub:google"), new("_confirms", "outside.client")]), Ct);

    [Fact]
    public async Task With_the_same_client_id_the_press_moves_and_every_connection_goes_on()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.OwnClientAsync(HubId);
        Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc")).Ok);
        var page = await ClientsPageAsync(w.A);
        Assert.Contains("nobody has to connect again", page);
        Assert.Contains("Use the JulOS client", page);
        Assert.Equal(1, await w.A.Count("select count(*) from outside_clients where provider = 'google'"));          // looking moves nothing
        Assert.Equal(HttpStatusCode.Forbidden, (await PressUseHubAsync(w.A, w.A.Ben)).StatusCode);                   // a member may not
        Assert.Equal(HttpStatusCode.SeeOther, (await PressUseHubAsync(w.A, w.A.Anna)).StatusCode);
        Assert.Equal(0, await w.A.Count("select count(*) from outside_clients where provider = 'google'"));
        Assert.Contains("http://localhost:8081", Assert.Single(w.Hub.Returns, r => r.Body.Contains("localhost:8081", StringComparison.Ordinal)).Body);          // the hub was asked for this app's return first
        Assert.True(await w.A.WorksAsync(w.A.Ben));
        Assert.DoesNotContain("Use the JulOS client", await ClientsPageAsync(w.A));
        await w.NothingEndedAsync();
    }

    [Fact]
    public async Task With_another_client_id_the_page_says_how_many_connect_again_and_the_press_revokes_nothing()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        await w.A.OwnClientAsync();
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        Assert.True((await w.A.ConnectAsync(w.A.Ben, "acc-ben")).Ok);
        Assert.Contains("2 people have to connect again", await ClientsPageAsync(w.A));
        Assert.Equal(HttpStatusCode.SeeOther, (await PressUseHubAsync(w.A, w.A.Anna)).StatusCode);
        Assert.Equal(2, await w.A.Count("select count(*) from outside_accounts where state = 'needs_reconnect' and state_reason = 'client_changed'"));
        await w.NothingEndedAsync();
        // connecting again goes through the hub
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        Assert.Equal(2, w.Hub.Returns.Count(r => r.Body.Contains("localhost:8081", StringComparison.Ordinal)));          // app A's two: the button's throwaway one and this connect
        Assert.True(await w.A.WorksAsync(w.A.Anna));
    }

    [Theory]
    [InlineData(404, "not_set")]                                                        // an older JulOS
    [InlineData(409, "origin")]                                                         // the hub refuses this app's address
    public async Task The_own_client_stays_when_the_hub_does_not_take_the_return_for_this_app(int status, string error)
    {
        await using var w = await World.CreateAsync();
        await w.A.OwnClientAsync();
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        w.Hub.ReturnAnswer = _ => Results.Json(new { error }, statusCode: status);
        var res = await PressUseHubAsync(w.A, w.A.Anna);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("JulOS does not accept the return from Google for this app yet. Nothing was changed.", await res.Content.ReadAsStringAsync(Ct));
        Assert.Equal(1, await w.A.Count("select count(*) from outside_clients where provider = 'google'"));
        Assert.Equal(1, await w.A.Count("select count(*) from outside_accounts where state = 'connected'"));
        Assert.Equal(0, await w.A.Count("select count(*) from account_audit where event = 'outside.client_moved'"));
        var auth = await w.A.GoAndComeBackAsync(w.A.Anna, "acc");                        // and a connect still uses the own client and its own address
        var q = System.Web.HttpUtility.ParseQueryString(auth.Query);
        Assert.Equal((OwnId, "http://localhost:8081/outside/google/callback"), (q["client_id"], q["redirect_uri"]));
        Assert.True((await w.A.FinishAsync(w.A.Anna)).Ok);
    }

    [Fact]
    public async Task A_connection_says_whether_it_is_on_the_hubs_client_and_no_button_is_offered_without_a_hub()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.A.ConnectAsync(w.A.Anna, "acc")).Ok);
        Assert.True((await w.A.RunAsync(w.A.Anna, w.A.Svc<ReadOutsideAccount>(), Google)).Value.HubClient);
        await w.B.OwnClientAsync();
        Assert.True((await w.B.ConnectAsync(w.B.Anna, "acc")).Ok);
        Assert.False((await w.B.RunAsync(w.B.Anna, w.B.Svc<ReadOutsideAccount>(), Google)).Value.HubClient);
        await w.B.LinkAsync("signin");                                              // the right is taken back
        Assert.DoesNotContain("Use the JulOS client", await ClientsPageAsync(w.B));
    }

    // ---- the migration ----

    [Fact]
    public async Task The_migration_marks_no_old_connection_and_drops_only_what_was_queued_where_the_hubs_client_is_the_only_one()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var accounts = AccountsModule.Migrations;
        var before = MigrationSet.From("accounts", [.. accounts.Scripts.Where(s => string.CompareOrdinal(s.Id, "accounts/036") < 0)]);
        await new Migrator(db.Data, [before]).RunAsync(Ct);
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        await db.ExecAsync("insert into users (id, name, password_hash, totp_secret) values ($1, 'ben', 'x', 'x'), ($2, 'cy', 'x', 'x')", user, other);
        // google: only the hub's copy. mail: an own client AND a copy. cal: an own client alone
        await db.ExecAsync("insert into outside_clients (provider, client_id, secret_sealed) values ('google-hub', 'hub-id', 's'), ('mail', 'own-id', 's'), ('mail-hub', 'hub-id', 's'), ('cal', 'own-id', 's')");
        await db.ExecAsync("insert into outside_revoke_queue (user_id, provider, token_sealed) values ($1, 'google', 't'), ($1, 'mail', 't'), ($1, 'cal', 't')", user);
        await db.ExecAsync("insert into outside_accounts (user_id, provider, account_label, refresh_sealed, client_id) values ($1, 'mail', 'a', 'r', 'own-id'), ($1, 'cal', 'b', 'r', null), ($2, 'mail', 'c', 'r', 'hub-id')", user, other);

        await new Migrator(db.Data, [accounts]).RunAsync(Ct);
        Assert.Equal(0, await db.ScalarAsync<long>("select count(*) from outside_accounts where hub_client"));
        Assert.Equal("cal,mail", await db.ScalarAsync<string>("select string_agg(provider, ',' order by provider) from outside_revoke_queue"));
        Assert.Equal("cal=own-id,mail=own-id", await db.ScalarAsync<string>("select string_agg(provider || '=' || coalesce(client_id, ''), ',' order by provider) from outside_revoke_queue"));
        // the trigger: an own client's token is queued, one with the hub's client id is not
        await db.ExecAsync("delete from outside_revoke_queue");
        await db.ExecAsync("delete from users");
        Assert.Equal("cal,mail", await db.ScalarAsync<string>("select string_agg(provider, ',' order by provider) from outside_revoke_queue"));
    }
}
