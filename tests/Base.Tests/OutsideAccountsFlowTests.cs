using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The connect of an app that opted in to several accounts (decision 912), with the start app, a real PostgreSQL and a Google that ends a grant per client and account: what a start may ask, whose account it may name, what the app's hook is told and what
/// the hub's order ends.
/// </summary>
public class OutsideAccountsFlowTests
{
    private const string ScopeA = "https://scope.example/a", ScopeW = "https://scope.example/w";
    private const string OwnId = "own-client.example", HubId = TestGoogleHub.ClientId;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OutsideProviderInput Google = new("google");

    /// <summary>What happens between the exchange and the save, and what the app's hook was told.</summary>
    private sealed class Spy
    {
        public Func<Task>? BeforeSave;
        public bool HookFails;
        public Guid? HookFailsFor;
        public List<(Guid User, Guid Account)> Ended { get; } = [];
    }

    private sealed class World : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestGoogle Provider;
        public required TestGoogleHub Hub;
        public required TestPerson Anna, Ben;
        public required Spy Spy;
        public ManualTime Clock => Kit.Accounts.Clock;
        public T Svc<T>() where T : notnull => Kit.App.Services.GetRequiredService<T>();
        public OutsideStore Store => Svc<OutsideStore>();
        public OutsideTokens Tokens => Svc<OutsideTokens>();

        /// <param name="max">The accounts the app lets one person connect.</param>
        /// <param name="hubClient">true: no own client, the app is linked to the hub and uses its client.</param>
        public static async Task<World> CreateAsync(int max = 5, bool hubClient = false)
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var provider = new TestGoogle();
            var hub = await TestGoogleHub.StartAsync();
            var spy = new Spy();
            async Task<OutsideIdentity?> Who(OutsideAccountRequest r, CancellationToken ct)
            {
                if (spy.BeforeSave is { } run) { spy.BeforeSave = null; await run(); }
                return provider.AccountOf(r.AccessToken) is { Length: > 0 } a ? new OutsideIdentity(a) : null;
            }
            async Task Ended(OutsideDisconnected gone, CancellationToken ct)
            {
                await gone.Tx.ExecAsync("delete from app_rows where account = $1 and user_id = $2", ct, gone.Account, gone.UserId);
                if (spy.HookFails || spy.HookFailsFor == gone.Account) throw new InvalidOperationException("the app cannot forget now");
                spy.Ended.Add((gone.UserId, gone.Account));
            }
            var kit = await StartAppKit.StartAsync(db,
                options: o => o with
                {
                    Outside = new OutsideOptions([OutsideProviders.Google([ScopeA], "/settings/google", Who, "items.write") with
                    {
                        MaxAccounts = max, OnDisconnect = Ended, ScopeSets = new Dictionary<string, IReadOnlyList<string>> { ["write"] = [ScopeW] },
                    }]),
                },
                configure: b => b.Services.AddSingleton(new OutsideHttp(new HttpClient(provider, disposeHandler: false))));
            kit.UseOrigin("http://localhost:8081");
            await db.ExecAsync("create table app_rows (user_id uuid not null, account uuid not null)");
            var w = new World { Db = db, Kit = kit, Provider = provider, Hub = hub, Spy = spy, Anna = await kit.AddPersonAsync("anna", "admin", "en"), Ben = await kit.AddPersonAsync("ben", "member", "en") };
            if (hubClient)
            {
                await w.Svc<HubSettingsStore>().SaveAsync(hub.Url, TestGoogleHub.SignInClient, "app-secret-0000", false, Ct);
                await w.Svc<HubKeyStore>().SaveAsync(hub.Url, null, TestGoogleHub.Key, Ct);
                await using var tx = await SqlTx.BeginAsync(w.Svc<DataSources>().Write, Ct);
                await w.Svc<AppConnectionStore>().SaveAsync(tx, hub.Url, "hub", "Test Hub", hub.Url, null, ["signin", "google"], "app-1", null, null, null, ConnectRules.Hash(TestGoogleHub.Key), null, null, Ct);
                await tx.CommitAsync(Ct);
            }
            else await w.Store.SetClientAsync("google", OwnId, "own-secret-0000", Ct);
            return w;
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

        /// <summary>The connect form with these fields: where the browser is sent, and the flow cookie (null when nobody is sent to Google).</summary>
        public async Task<(Uri To, string? Cookie, HttpResponseMessage Answer)> StartAsync(TestPerson who, params (string Name, string Value)[] fields)
        {
            var res = await Kit.Client.SendAsync(Kit.Post("/outside/google/connect", who, who.FormToken, fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value))), Ct);
            var to = OutsideDoorTests.World.GoneOn(res, await res.Content.ReadAsStringAsync(Ct));
            return (to, StartAppKit.SetCookie(res, OutsideDoorTests.FlowCookie).Value, res);
        }

        /// <summary>The whole way: the form, the consent for <paramref name="account"/> at Google, the callback and the finish.</summary>
        public async Task<Result<OutsideConnected>> ConnectAsync(TestPerson who, string account, params (string Name, string Value)[] fields)
        {
            var (auth, cookie, _) = await StartAsync(who, fields);
            Assert.NotNull(cookie);
            var state = System.Web.HttpUtility.ParseQueryString(auth.Query)["state"]!;
            var back = await Kit.Client.SendAsync(Kit.Get($"/outside/google/callback?code={Provider.Consent(auth, account)}&state={state}", null, null, OutsideDoorTests.FlowCookie + "=" + cookie), Ct);
            Assert.Contains("result=ready", await back.Content.ReadAsStringAsync(Ct));
            return await RunAsync(who, Svc<FinishOutsideConnect>(), Google);
        }

        /// <summary>A connect that must work: the account's id. The clock moves, so "the longest connected" is one account.</summary>
        public async Task<Guid> AddedAsync(TestPerson who, string account)
        {
            Clock.Advance(TimeSpan.FromSeconds(5));
            var r = await ConnectAsync(who, account);
            Assert.True(r.Ok, r.Error?.Code);
            await Db.ExecAsync("insert into app_rows values ($1, $2)", who.Id, r.Value.Account);
            return r.Value.Account;
        }

        public async Task<OutsideAccountView[]> AccountsAsync(TestPerson who) => [.. (await RunAsync(who, Svc<ReadOutsideAccounts>(), Google)).Value.Accounts];

        public async Task<string[]> LabelsAsync(TestPerson who) => [.. (await AccountsAsync(who)).Select(a => (a.IsDefault ? "*" : "") + a.Label)];

        /// <summary>The state of every row, to see that nothing changed.</summary>
        public Task<string> RowsAsync() => Db.ScalarAsync<string>(
            "select coalesce(string_agg(concat_ws('|', id, user_id, account_label, generation, state, scopes, is_default, refresh_sealed, access_sealed), ';' order by id), '') from outside_accounts");

        public Task<long> Count(string sql, params object?[] args) => Db.ScalarAsync<long>(sql, args);

        public async ValueTask DisposeAsync()
        {
            await Kit.DisposeAsync();
            await Hub.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    private static string Scopes(Uri auth) => System.Web.HttpUtility.ParseQueryString(auth.Query)["scope"]!;

    private static (string, string) Account(Guid id) => ("account", id.ToString("D"));

    // ---- add ----

    [Fact]
    public async Task A_further_connect_adds_an_account_and_the_same_account_again_stays_one_row()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        w.Clock.Advance(TimeSpan.FromSeconds(5));          // the list is by the time of the connect
        var two = await w.ConnectAsync(w.Anna, "two@example.com", ("add", "1"));
        Assert.False(two.Value.Switched);
        Assert.NotEqual(one, two.Value.Account);
        Assert.Equal(["*one@example.com", "two@example.com"], await w.LabelsAsync(w.Anna));
        Assert.Empty(w.Provider.RevokeCalls);

        var before = await w.RowsAsync();
        foreach (var fields in new (string, string)[][] { [], [("add", "1")] })
        {
            var again = await w.ConnectAsync(w.Anna, "ONE@example.com", fields);
            Assert.Equal("outside.already_connected", again.Error!.Code);
        }
        Assert.Equal(before, await w.RowsAsync());
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal((2, 5), ((await w.AccountsAsync(w.Anna)).Length, (await w.RunAsync(w.Anna, w.Svc<ReadOutsideAccounts>(), Google)).Value.MaxAccounts));
        Assert.Equal("one@example.com", (await w.RunAsync(w.Anna, w.Svc<ReadOutsideAccount>(), Google)).Value.Label);          // the call without an id: the default
    }

    [Fact]
    public async Task A_sixth_account_is_refused_at_the_start_and_in_the_save_when_another_connect_was_faster()
    {
        await using var w = await World.CreateAsync();
        for (var i = 1; i <= 4; i++) await w.AddedAsync(w.Anna, $"a{i}@example.com");
        w.Spy.BeforeSave = async () =>                                             // the fifth is saved by another flow while this one is at Google
        {
            await using var tx = await SqlTx.BeginAsync(w.Svc<DataSources>().Write, Ct);
            Assert.Equal(OutsideAddResult.Added, (await w.Store.AddAsync(tx, w.Anna.Id, "google", "a5@example.com", "r", "a", w.Clock.GetUtcNow(), ScopeA, null, false, 5, Ct)).Result);
            await tx.CommitAsync(Ct);
        };
        var sixth = await w.ConnectAsync(w.Anna, "a6@example.com", ("add", "1"));
        Assert.Equal("outside.too_many", sixth.Error!.Code);
        Assert.Equal(5, await w.Count("select count(*) from outside_accounts"));
        Assert.False(w.Provider.Alive(OwnId, "a6@example.com"));                    // nothing depends on that grant
        Assert.True(w.Provider.Alive(OwnId, "a4@example.com"));

        var (to, cookie, answer) = await w.StartAsync(w.Anna, ("add", "1"));
        Assert.Null(cookie);
        Assert.Contains("result=failed", to.Query);
        Assert.Contains("err.outside.too_many", StartAppKit.SetCookie(answer, "startapp_hint").Value);
        Assert.Equal(0, await w.Count("select count(*) from outside_flows"));
    }

    [Fact]
    public async Task Adding_an_account_that_needs_to_be_connected_again_connects_it_unless_that_would_lose_rights()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        Assert.True((await w.ConnectAsync(w.Anna, "two@example.com", Account(two), ("more", "write"))).Ok);
        await w.Db.ExecAsync("update outside_accounts set state = 'needs_reconnect'");

        var again = await w.ConnectAsync(w.Anna, "one@example.com", ("add", "1"));
        Assert.Equal(one, again.Value.Account);
        Assert.Equal("connected", (await w.Store.GetAsync(w.Anna.Id, "google", one, Ct))!.State);

        var before = await w.RowsAsync();                                           // "two" holds more than a plain add asks
        Assert.Equal("outside.reconnect_needed", (await w.ConnectAsync(w.Anna, "two@example.com", ("add", "1"))).Error!.Code);
        Assert.Equal(before, await w.RowsAsync());
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(2, (await w.AccountsAsync(w.Anna)).Length);
    }

    // ---- connect again and more rights ----

    [Fact]
    public async Task Connect_again_keeps_the_id_and_another_account_coming_back_changes_nothing()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        await w.Db.ExecAsync("update outside_accounts set state = 'needs_reconnect' where id = $1", two);
        var again = await w.ConnectAsync(w.Anna, "two@example.com", Account(two));
        Assert.Equal((two, false), (again.Value.Account, again.Value.Switched));
        Assert.Equal("connected", (await w.Store.GetAsync(w.Anna.Id, "google", two, Ct))!.State);

        var before = await w.RowsAsync();
        Assert.Equal("outside.other_account", (await w.ConnectAsync(w.Anna, "three@example.com", Account(two))).Error!.Code);
        Assert.False(w.Provider.Alive(OwnId, "three@example.com"));                 // the grant nothing depends on is ended
        Assert.Equal("outside.other_account", (await w.ConnectAsync(w.Anna, "one@example.com", Account(two))).Error!.Code);
        Assert.True(w.Provider.Alive(OwnId, "one@example.com"));                    // the person's other account keeps its grant
        Assert.Equal(before, await w.RowsAsync());
        Assert.Equal(["*one@example.com", "two@example.com"], await w.LabelsAsync(w.Anna));
        Assert.NotEqual(one, two);
    }

    [Fact]
    public async Task More_rights_are_asked_and_kept_for_one_account_only_and_only_a_declared_set_is_taken()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");

        w.Provider.GrantedScope = ScopeA;                                           // Google gives less than this flow asked
        Assert.Equal("outside.scope", (await w.ConnectAsync(w.Anna, "two@example.com", Account(two), ("more", "write"))).Error!.Code);
        w.Provider.GrantedScope = null;

        var (auth, _, _) = await w.StartAsync(w.Anna, Account(two), ("more", "write"));
        Assert.Equal($"{ScopeA} {ScopeW}", Scopes(auth));
        Assert.Equal("false", System.Web.HttpUtility.ParseQueryString(auth.Query)["include_granted_scopes"]);
        Assert.True((await w.ConnectAsync(w.Anna, "two@example.com", Account(two), ("more", "write"))).Ok);
        var accounts = await w.AccountsAsync(w.Anna);
        Assert.Equal([ScopeA], accounts.Single(a => a.Id == one).Scopes);
        Assert.Equal([ScopeA, ScopeW], accounts.Single(a => a.Id == two).Scopes);

        Assert.Equal($"{ScopeA} {ScopeW}", Scopes((await w.StartAsync(w.Anna, Account(two))).To));          // connecting again keeps what the account holds
        Assert.Equal(ScopeA, Scopes((await w.StartAsync(w.Anna, Account(one))).To));
        Assert.Equal(ScopeA, Scopes((await w.StartAsync(w.Anna)).To));

        // never a scope from the request: an unknown name, a scope itself, a set without an account, two things at once, an id that is none
        await w.Db.ExecAsync("delete from outside_flows");
        foreach (var fields in new (string, string)[][] { [Account(two), ("more", "nothing")], [Account(two), ("more", ScopeW)], [("more", "write")], [Account(two), ("add", "1")], [("account", "not-an-id")] })
        {
            var (to, cookie, _) = await w.StartAsync(w.Anna, fields);
            Assert.Null(cookie);
            Assert.Contains("result=failed", to.Query);
        }
        Assert.Equal(0, await w.Count("select count(*) from outside_flows"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_grant_for_an_account_that_was_disconnected_while_the_finish_ran_is_ended_but_never_on_the_hubs_client(bool hubClient)
    {
        await using var w = await World.CreateAsync(hubClient: hubClient);
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        w.Spy.BeforeSave = async () => await w.Db.ExecAsync("delete from outside_accounts where id = $1", one);          // gone, and nothing queued for it
        Assert.Equal("outside.account_gone", (await w.ConnectAsync(w.Anna, "one@example.com", Account(one))).Error!.Code);
        Assert.Equal(0, await w.Count("select count(*) from outside_accounts"));
        Assert.Equal(0, await w.Count("select count(*) from outside_revoke_queue"));
        if (hubClient) Assert.Empty(w.Provider.RevokeCalls);
        else
        {
            Assert.Single(w.Provider.RevokeCalls);
            Assert.False(w.Provider.Alive(OwnId, "one@example.com"));
        }
    }

    // ---- another person ----

    [Fact]
    public async Task Another_persons_account_id_can_be_neither_connected_again_nor_read_nor_disconnected()
    {
        await using var w = await World.CreateAsync();
        var bens = await w.AddedAsync(w.Ben, "ben@example.com");
        await w.AddedAsync(w.Anna, "anna@example.com");
        var before = await w.RowsAsync();

        var (to, cookie, _) = await w.StartAsync(w.Anna, Account(bens));
        Assert.Null(cookie);
        Assert.Contains("result=failed", to.Query);
        Assert.Equal("outside.account_gone", (await w.RunAsync(w.Anna, w.Svc<DisconnectOutsideAccount>(), new OutsideAccountInput("google", bens))).Error!.Code);
        Assert.Null(await w.Tokens.AccessTokenAsync(w.Anna.Id, "google", bens, Ct));
        var bensToken = (await w.Store.GetAsync(w.Ben.Id, "google", bens, Ct))!.AccessToken!;
        Assert.Equal(OutsideRejection.Reconnect, await w.Tokens.RejectedAsync(w.Anna.Id, "google", bens, bensToken, Ct));
        Assert.DoesNotContain(await w.AccountsAsync(w.Anna), a => a.Id == bens);
        Assert.Equal("outside.account_in_use", (await w.ConnectAsync(w.Anna, "BEN@example.com")).Error!.Code);
        Assert.Equal(before, await w.RowsAsync());
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Empty(w.Spy.Ended);
    }

    // ---- one broken, one gone ----

    [Fact]
    public async Task A_broken_account_does_not_touch_the_others()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        var held = (await w.Store.GetAsync(w.Anna.Id, "google", one, Ct))!.RefreshToken!;
        using (var google = new HttpClient(w.Provider, disposeHandler: false))          // the person takes the access back at Google
            await google.PostAsync(w.Svc<OutsideRegistry>().Find("google")!.RevokeUrl, new FormUrlEncodedContent([new("token", held)]), Ct);
        w.Clock.Advance(TimeSpan.FromHours(2));

        Assert.Null(await w.Tokens.AccessTokenAsync(w.Anna.Id, "google", one, Ct));
        var token = await w.Tokens.AccessTokenAsync(w.Anna.Id, "google", two, Ct);
        Assert.NotNull(token);
        Assert.Null(await w.Tokens.AccessTokenAsync(w.Anna.Id, "google", Ct));          // the default is the broken one
        var accounts = await w.AccountsAsync(w.Anna);
        Assert.Equal(("needs_reconnect", "invalid_grant"), (accounts.Single(a => a.Id == one).State, accounts.Single(a => a.Id == one).StateReason));
        Assert.Equal("connected", accounts.Single(a => a.Id == two).State);

        Assert.Equal(OutsideRejection.Retry, await w.Tokens.RejectedAsync(w.Anna.Id, "google", two, token, Ct));
        var fresh = await w.Tokens.AccessTokenAsync(w.Anna.Id, "google", two, Ct);
        Assert.NotEqual(token, fresh);
        Assert.Equal(OutsideRejection.Reconnect, await w.Tokens.RejectedAsync(w.Anna.Id, "google", two, fresh!, Ct));
        Assert.Equal("unauthorized", (await w.Store.GetAsync(w.Anna.Id, "google", two, Ct))!.StateReason);
    }

    [Fact]
    public async Task A_disconnect_ends_one_account_and_the_app_forgets_it_in_the_same_transaction()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");

        w.Spy.HookFails = true;                                                     // the app cannot forget: nothing goes
        var failed = false;
        try { failed = !(await w.RunAsync(w.Anna, w.Svc<DisconnectOutsideAccount>(), new OutsideAccountInput("google", one))).Ok; }
        catch (InvalidOperationException) { failed = true; }
        Assert.True(failed);
        Assert.Equal((2, 2), (await w.Count("select count(*) from outside_accounts"), await w.Count("select count(*) from app_rows")));
        Assert.Empty(w.Provider.RevokeCalls);
        w.Spy.HookFails = false;

        Assert.True((await w.RunAsync(w.Anna, w.Svc<DisconnectOutsideAccount>(), new OutsideAccountInput("google", one))).Ok);
        Assert.Equal([(w.Anna.Id, one)], w.Spy.Ended);
        Assert.Equal(1, await w.Count("select count(*) from app_rows where account = $1", two));
        Assert.Equal(1, await w.Count("select count(*) from app_rows"));
        Assert.Equal(["*two@example.com"], await w.LabelsAsync(w.Anna));
        Assert.False(w.Provider.Alive(OwnId, "one@example.com"));
        Assert.True(w.Provider.Alive(OwnId, "two@example.com"));

        Assert.True((await w.RunAsync(w.Anna, w.Svc<DisconnectOutside>(), Google)).Ok);          // without an id: the default, and the app is told too
        Assert.Equal([(w.Anna.Id, one), (w.Anna.Id, two)], w.Spy.Ended);
        Assert.Empty(await w.AccountsAsync(w.Anna));
    }

    [Fact]
    public async Task Removing_the_client_tells_the_app_every_connection_that_went()
    {
        await using var w = await World.CreateAsync();
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        var bens = await w.AddedAsync(w.Ben, "ben@example.com");
        Assert.True((await w.RunAsync(w.Anna, w.Svc<RemoveOutsideClient>(), Google)).Ok);
        Assert.Equal(new[] { one, two, bens }.Order(), w.Spy.Ended.Select(e => e.Account).Order());
        Assert.Equal((0, 0), (await w.Count("select count(*) from outside_accounts"), await w.Count("select count(*) from app_rows")));
        Assert.Equal(3, await w.Count("select count(*) from outside_revoke_queue"));
    }

    // ---- an app with one account ----

    [Fact]
    public async Task With_one_account_another_one_replaces_it_under_a_new_id_and_the_app_is_told_the_old_one_ended()
    {
        await using var w = await World.CreateAsync(max: 1);
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var same = await w.ConnectAsync(w.Anna, "one@example.com");
        Assert.Equal((one, false), (same.Value.Account, same.Value.Switched));
        Assert.Empty(w.Spy.Ended);
        var other = await w.ConnectAsync(w.Anna, "two@example.com");
        Assert.True(other.Value.Switched);
        Assert.NotEqual(one, other.Value.Account);
        Assert.Equal([(w.Anna.Id, one)], w.Spy.Ended);
        Assert.Equal(["*two@example.com"], await w.LabelsAsync(w.Anna));
        Assert.Equal(0, await w.Count("select count(*) from app_rows"));
        Assert.False(w.Provider.Alive(OwnId, "one@example.com"));

        var (_, cookie, answer) = await w.StartAsync(w.Anna, ("add", "1"));
        Assert.Null(cookie);
        Assert.Contains("err.outside.too_many", StartAppKit.SetCookie(answer, "startapp_hint").Value);
        Assert.True((await w.ConnectAsync(w.Anna, "two@example.com", Account(other.Value.Account))).Ok);
    }

    [Fact]
    public async Task A_hook_that_throws_when_another_account_replaces_one_keeps_the_old_one_and_ends_the_new_grant()
    {
        await using var w = await World.CreateAsync(max: 1);
        await w.AddedAsync(w.Anna, "one@example.com");
        var before = await w.RowsAsync();
        w.Spy.HookFails = true;
        var failed = false;
        try { failed = !(await w.ConnectAsync(w.Anna, "two@example.com")).Ok; }
        catch (InvalidOperationException) { failed = true; }
        Assert.True(failed);
        Assert.Equal(before, await w.RowsAsync());
        Assert.False(w.Provider.Alive(OwnId, "two@example.com"));
        Assert.True(w.Provider.Alive(OwnId, "one@example.com"));
    }

    // ---- the hub's order ----

    private static async Task<string> OrderAsync(World w, string action)
    {
        var token = w.Hub.GrantToken(action, "sub-anna", w.Clock.GetUtcNow());
        var res = await w.Kit.Client.PostAsync(HubPaths.GoogleGrant, new FormUrlEncodedContent([new("token", token)]), Ct);
        Assert.Equal(System.Net.HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task The_hubs_order_ends_every_account_on_its_client_and_only_those()
    {
        await using var w = await World.CreateAsync(hubClient: true);
        await w.Db.ExecAsync("update users set hub_sub = 'sub-anna' where id = $1", w.Anna.Id);
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        var own = await w.AddedAsync(w.Anna, "own@example.com");
        await w.Db.ExecAsync("update outside_accounts set hub_client = false, client_id = $2 where id = $1", own, OwnId);          // a connection on an own other client

        Assert.Equal("{\"connected\":true}", await OrderAsync(w, "status"));
        Assert.Equal("{\"revoked\":true}", await OrderAsync(w, "revoke"));
        Assert.False(w.Provider.Alive(HubId, "one@example.com"));
        Assert.False(w.Provider.Alive(HubId, "two@example.com"));
        Assert.Equal(2, w.Provider.RevokeCalls.Count);
        Assert.Equal(new[] { one, two }.Order(), w.Spy.Ended.Select(e => e.Account).Order());
        Assert.Equal(["*own@example.com"], await w.LabelsAsync(w.Anna));
        Assert.Equal(0, await w.Count("select count(*) from outside_revoke_queue"));
        Assert.Equal("{\"connected\":false}", await OrderAsync(w, "status"));
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, "revoke"));
    }

    [Fact]
    public async Task A_hook_that_fails_for_one_account_keeps_that_one_only_and_the_hubs_order_is_not_confirmed()
    {
        await using var w = await World.CreateAsync(hubClient: true);
        await w.Db.ExecAsync("update users set hub_sub = 'sub-anna' where id = $1", w.Anna.Id);
        await w.AddedAsync(w.Anna, "one@example.com");
        var two = await w.AddedAsync(w.Anna, "two@example.com");
        await w.AddedAsync(w.Anna, "three@example.com");
        w.Spy.HookFailsFor = two;

        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, "revoke"));
        Assert.Equal(["*two@example.com"], await w.LabelsAsync(w.Anna));
        Assert.Equal(1, await w.Count("select count(*) from app_rows where account = $1", two));
        Assert.Equal(1, await w.Count("select count(*) from app_rows"));
        Assert.False(w.Provider.Alive(HubId, "one@example.com"));
        Assert.True(w.Provider.Alive(HubId, "two@example.com"));
        Assert.False(w.Provider.Alive(HubId, "three@example.com"));

        w.Spy.HookFailsFor = null;                                                  // the hub asks again
        Assert.Equal("{\"revoked\":true}", await OrderAsync(w, "revoke"));
        Assert.Empty(await w.AccountsAsync(w.Anna));
    }

    [Fact]
    public async Task The_hubs_order_is_not_confirmed_until_Google_answered_for_every_account_and_nothing_else_revokes_on_its_client()
    {
        await using var w = await World.CreateAsync(hubClient: true);
        await w.Db.ExecAsync("update users set hub_sub = 'sub-anna' where id = $1", w.Anna.Id);
        var one = await w.AddedAsync(w.Anna, "one@example.com");
        await w.AddedAsync(w.Anna, "two@example.com");
        await w.AddedAsync(w.Anna, "three@example.com");

        // a refused connect again, a disconnect of one account: Google hears nothing
        Assert.Equal("outside.other_account", (await w.ConnectAsync(w.Anna, "four@example.com", Account(one))).Error!.Code);
        Assert.True((await w.RunAsync(w.Anna, w.Svc<DisconnectOutsideAccount>(), new OutsideAccountInput("google", one))).Ok);
        Assert.Empty(w.Provider.RevokeCalls);
        Assert.Equal(0, await w.Count("select count(*) from outside_revoke_queue"));

        w.Provider.FailRevoke = 503;
        Assert.Equal("{\"revoked\":false}", await OrderAsync(w, "revoke"));
        Assert.Equal(0, await w.Count("select count(*) from outside_accounts"));
        Assert.Equal(2, await w.Count("select count(*) from outside_revoke_queue where by_hub"));
        w.Provider.FailRevoke = null;
        w.Clock.Advance(TimeSpan.FromMinutes(2));
        await w.Svc<OutsideRevoker>().RunDueAsync(Ct);
        Assert.Equal(0, await w.Count("select count(*) from outside_revoke_queue"));
        Assert.False(w.Provider.Alive(HubId, "two@example.com"));
        Assert.False(w.Provider.Alive(HubId, "three@example.com"));
        Assert.True(w.Provider.Alive(HubId, "one@example.com"));

        // a person deleted here with two accounts on the hub's client: nothing is queued
        await w.AddedAsync(w.Ben, "b1@example.com");
        await w.AddedAsync(w.Ben, "b2@example.com");
        Assert.Equal(1, await w.Kit.Accounts.Users.DeleteAsync(w.Ben.Id, Ct));
        Assert.Equal((0, 0), (await w.Count("select count(*) from outside_accounts"), await w.Count("select count(*) from outside_revoke_queue")));
    }
}
