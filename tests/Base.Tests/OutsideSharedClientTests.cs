using System.Net;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// TWO apps on the ONE Google client of the hub (decision 892), each with its own database, both linked to the small hub of the tests, Google played by <see cref="TestGoogle"/>: nothing done in one app ends the access of the other, a connect goes
/// through the hub's one return address, and ending the whole grant is the hub's own order.
/// </summary>
public class OutsideSharedClientTests
{
    private const string Scope = "https://scope.example/a";
    private const string HubId = TestGoogleHub.ClientId;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OutsideProviderInput Google = new("google");

    private sealed class App : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestGoogle Provider;
        public required TestGoogleHub Hub;
        public required TestPerson Anna, Ben;
        public ManualTime Clock => Kit.Accounts.Clock;
        public T Svc<T>() where T : notnull => Kit.App.Services.GetRequiredService<T>();
        public OutsideStore Store => Svc<OutsideStore>();

        public static async Task<App> CreateAsync(TestGoogle provider, TestGoogleHub hub, string origin, bool linked = true)
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var kit = await StartAppKit.StartAsync(db,
                options: o => o with { Outside = new OutsideOptions([OutsideProviders.Google([Scope], "/settings/google", (r, _) => Task.FromResult(provider.AccountOf(r.AccessToken) is { Length: > 0 } a ? new OutsideIdentity(a) : null), "items.write")]) },
                configure: b => b.Services.AddSingleton(new OutsideHttp(new HttpClient(provider, disposeHandler: false))));
            kit.UseOrigin(origin);
            var app = new App { Db = db, Kit = kit, Provider = provider, Hub = hub, Anna = await kit.AddPersonAsync("anna", "admin"), Ben = await kit.AddPersonAsync("ben", "member") };
            if (linked) await app.LinkAsync();
            return app;
        }

        /// <summary>This app holds the hub's key as a connect makes it, with the right <c>google</c>.</summary>
        public async Task LinkAsync(params string[] scopes)
        {
            await Svc<HubKeyStore>().SaveAsync(Hub.Url, null, TestGoogleHub.Key, Ct);
            await using var tx = await SqlTx.BeginAsync(Svc<DataSources>().Write, Ct);
            await Svc<AppConnectionStore>().SaveAsync(tx, Hub.Url, "hub", "Test Hub", Hub.Url, null, scopes.Length > 0 ? scopes : ["signin", "google"], "app-1", null, null, null, ConnectRules.Hash(TestGoogleHub.Key), null, null, Ct);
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

        public Task<long> Count(string sql, params object?[] args) => Db.ScalarAsync<long>(sql, args);

        public async ValueTask DisposeAsync()
        {
            await Kit.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    /// <summary>Two apps, one hub, one Google.</summary>
    private sealed class World : IAsyncDisposable
    {
        public required TestGoogle Provider;
        public required TestGoogleHub Hub;
        public required App A, B;

        public static async Task<World> CreateAsync()
        {
            var provider = new TestGoogle();
            var hub = await TestGoogleHub.StartAsync();
            return new World { Provider = provider, Hub = hub, A = await App.CreateAsync(provider, hub, "http://localhost:8081"), B = await App.CreateAsync(provider, hub, "http://localhost:8082") };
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
}
