using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Web;

namespace Base.Tests;

/// <summary>Several accounts of one provider for one person (decision 912, migration 038) against a real PostgreSQL: the upgrade of existing rows, the store by account id and the connect.</summary>
public class OutsideAccountsManyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_upgrade_gives_every_existing_connection_an_id_and_the_default_mark_and_its_sealed_tokens_still_open()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var all = TestDb.Sets;
        var before = all.Select(s => s.Name == "accounts" ? new MigrationSet(s.Name, [.. s.Scripts.Where(m => string.CompareOrdinal(m.Id, "accounts/038") < 0)]) : s).ToList();
        await new Migrator(db.Data, before).RunAsync(Ct);

        var box = new SecretBox(TestKeys.Key);
        var users = new UserStore(db.Data, box);
        var anna = (await users.CreateAsync("anna", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["admin"], replacePending: false, Ct)).Id;
        var ben = (await users.CreateAsync("ben", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["member"], replacePending: false, Ct)).Id;
        foreach (var (who, label) in new[] { (anna, "a@example.com"), (ben, "b@example.com") })
            await db.ExecAsync("insert into outside_accounts (user_id, provider, account_label, refresh_sealed, scopes) values ($1, 'google', $2, $3, 's')",
                who, label, box.SealText("refresh-" + label, OutsideStore.Owner("refresh", "google", who)));

        await new Migrator(db.Data, all).RunAsync(Ct);

        Assert.Equal(2, await db.ScalarAsync<long>("select count(distinct id) from outside_accounts where is_default"));
        var store = new OutsideStore(db.Data, box, new ManualTime(DateTimeOffset.UtcNow));
        Assert.Equal("refresh-a@example.com", (await store.GetAsync(anna, "google", Ct))!.RefreshToken);
        Assert.Equal("refresh-b@example.com", (await store.GetAsync(ben, "google", Ct))!.RefreshToken);
        // at most one default per person and provider, and one person per account, as before
        var two = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecAsync("insert into outside_accounts (user_id, provider, account_label) values ($1, 'google', 'another@example.com')", anna));
        Assert.Equal("23505", two.SqlState);
        var taken = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecAsync("insert into outside_accounts (user_id, provider, account_label, is_default) values ($1, 'google', 'B@EXAMPLE.COM', false)", anna));
        Assert.Equal("23505", taken.SqlState);
    }

    private static OutsideProvider Provider() => OutsideProviders.Google(["https://scope.example/a"], "/settings/google", (_, _) => Task.FromResult<OutsideIdentity?>(null));

    [Fact]
    public void An_app_opts_in_with_two_to_five_accounts_and_declares_the_larger_sets_it_may_ask_for()
    {
        Assert.Equal(1, Provider().MaxAccounts);
        foreach (var n in new[] { 1, 5 }) Assert.Null((Provider() with { MaxAccounts = n }).Problem(false));
        foreach (var n in new[] { 0, 6, -1 }) Assert.Contains("MaxAccounts", (Provider() with { MaxAccounts = n }).Problem(false));
        var sets = new Dictionary<string, IReadOnlyList<string>> { ["write"] = ["https://scope.example/w"], ["more"] = ["https://scope.example/m1", "https://scope.example/m2"] };
        var p = Provider() with { ScopeSets = sets };
        Assert.Null(p.Problem(false));
        Assert.Contains("ScopeSets", (p with { ScopeSets = new Dictionary<string, IReadOnlyList<string>> { ["Not Plain"] = ["x"] } }).Problem(false));
        Assert.Contains("ScopeSets", (p with { ScopeSets = new Dictionary<string, IReadOnlyList<string>> { ["x"] = [] } }).Problem(false));
        Assert.Contains("ScopeSets", (p with { ScopeSets = new Dictionary<string, IReadOnlyList<string>> { ["x"] = ["a b"] } }).Problem(false));

        // what a flow asks: the base scopes, the named set, and the sets the account holds in full already; never anything else
        Assert.Equal(["https://scope.example/a"], p.AskedScopes([], null));
        Assert.Equal(["https://scope.example/a", "https://scope.example/w"], p.AskedScopes(["https://scope.example/a"], "write"));
        Assert.Equal(["https://scope.example/a", "https://scope.example/w"], p.AskedScopes(["https://scope.example/a", "https://scope.example/w", "https://scope.example/foreign", "https://scope.example/m1"], null));
        Assert.Null(p.AskedScopes([], "https://scope.example/w"));
        Assert.Null(p.AskedScopes([], "unknown"));
    }

    // ---- the store by account id ----

    private sealed class Rig : IAsyncDisposable
    {
        public required TestDb Db;
        public required ManualTime Clock;
        public required OutsideStore Store;
        public required Guid Anna, Ben;

        public static async Task<Rig> CreateAsync()
        {
            var db = await TestDb.CreateAsync();
            var clock = new ManualTime(DateTimeOffset.UtcNow);
            var box = new SecretBox(TestKeys.Key);
            var users = new UserStore(db.Data, box);
            var anna = await users.CreateAsync("anna", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["admin"], replacePending: false, Ct);
            var ben = await users.CreateAsync("ben", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["member"], replacePending: false, Ct);
            var store = new OutsideStore(db.Data, box, clock);
            await store.SetClientAsync("google", "client-id.example", "client-secret-value", Ct);
            return new Rig { Db = db, Clock = clock, Store = store, Anna = anna.Id, Ben = ben.Id };
        }

        /// <summary>One more account, a minute after the one before.</summary>
        public async Task<OutsideAdded> AddAsync(Guid who, string label, int max = 5)
        {
            Clock.Advance(TimeSpan.FromMinutes(1));
            await using var tx = await SqlTx.BeginAsync(Db.Data, Ct);
            var added = await Store.AddAsync(tx, who, "google", label, "refresh-" + label, "access-" + label, Clock.GetUtcNow().AddHours(1), "s", null, false, max, Ct);
            await tx.CommitAsync(Ct);
            return added;
        }

        public async Task<string[]> LabelsAsync(Guid who) => [.. (await Store.ListAsync(who, "google", Ct)).Select(a => (a.IsDefault ? "*" : "") + a.Label)];

        public async ValueTask DisposeAsync() => await Db.DisposeAsync();
    }

    [Fact]
    public async Task Another_persons_account_id_reads_changes_and_removes_nothing()
    {
        await using var r = await Rig.CreateAsync();
        var bens = (await r.AddAsync(r.Ben, "ben@example.com")).Id!.Value;
        await r.AddAsync(r.Anna, "anna@example.com");
        var before = (await r.Store.GetAsync(r.Ben, "google", bens, Ct))!;
        var until = r.Clock.GetUtcNow().AddHours(2);

        Assert.Null(await r.Store.GetAsync(r.Anna, "google", bens, Ct));
        Assert.False((await r.Store.ViewAsync(r.Anna, "google", bens, Ct)).Connected);
        Assert.False(await r.Store.IsOnHubClientAsync(r.Anna, "google", bens, Ct));
        Assert.False(await r.Store.SaveAccessAsync(r.Anna, "google", bens, before.Generation, "stolen", until, "stolen-refresh", null, false, Ct));
        await r.Store.RejectAccessAsync(r.Anna, "google", bens, before.Generation, Ct);
        Assert.False(await r.Store.SetStateAsync(r.Anna, "google", bens, before.Generation, OutsideState.NeedsReconnect, "invalid_grant", Ct));
        await using (var tx = await SqlTx.BeginAsync(r.Db.Data, Ct))
        {
            Assert.False(await r.Store.SaveAsync(tx, r.Anna, "google", bens, "ben@example.com", "stolen-refresh", "stolen", until, "s", null, false, Ct));
            await tx.CommitAsync(Ct);
        }
        Assert.False(await r.Store.ForgetAsync(r.Anna, "google", bens, Ct));
        Assert.False((await r.Store.ForgetForHubAsync(r.Anna, "google", bens, Ct)).Forgot);

        var now = (await r.Store.GetAsync(r.Ben, "google", bens, Ct))!;
        Assert.Equal((before.RefreshToken, before.AccessToken, before.Generation, before.State, before.RejectedAt), (now.RefreshToken, now.AccessToken, now.Generation, now.State, now.RejectedAt));
        Assert.Equal(["*anna@example.com"], await r.LabelsAsync(r.Anna));
    }

    [Fact]
    public async Task The_same_account_twice_is_one_row_a_sixth_is_refused_and_one_person_per_account_stays()
    {
        await using var r = await Rig.CreateAsync();
        var first = await r.AddAsync(r.Anna, "one@example.com");
        Assert.Equal(OutsideAddResult.Added, first.Result);
        Assert.Equal((OutsideAddResult.Already, first.Id), await r.AddAsync(r.Anna, "ONE@example.com") is var again ? (again.Result, again.Id) : default);
        foreach (var label in new[] { "two", "three", "four", "five" }) Assert.Equal(OutsideAddResult.Added, (await r.AddAsync(r.Anna, label)).Result);
        Assert.Equal(OutsideAddResult.Full, (await r.AddAsync(r.Anna, "six")).Result);
        Assert.Equal(["*one@example.com", "two", "three", "four", "five"], await r.LabelsAsync(r.Anna));
        var taken = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => r.AddAsync(r.Ben, "TWO"));
        Assert.Equal("23505", taken.SqlState);
    }

    [Fact]
    public async Task Two_connects_at_the_same_moment_cannot_pass_the_limit_and_make_one_default()
    {
        await using var r = await Rig.CreateAsync();
        for (var round = 0; round < 3; round++)
        {
            var both = await Task.WhenAll(r.AddAsync(r.Anna, "a" + round, max: 1), r.AddAsync(r.Anna, "b" + round, max: 1));
            Assert.Equal([OutsideAddResult.Added, OutsideAddResult.Full], both.Select(x => x.Result).Order());
            Assert.Single(await r.Store.ListAsync(r.Anna, "google", Ct));
            Assert.True(await r.Store.ForgetAsync(r.Anna, "google", Ct));
        }
        var two = await Task.WhenAll(r.AddAsync(r.Anna, "x"), r.AddAsync(r.Anna, "y"));
        Assert.All(two, x => Assert.Equal(OutsideAddResult.Added, x.Result));
        Assert.Single(await r.Store.ListAsync(r.Anna, "google", Ct), a => a.IsDefault);
    }

    [Fact]
    public async Task Disconnecting_one_account_leaves_the_others_and_the_default_moves_to_the_longest_connected_one_that_works()
    {
        await using var r = await Rig.CreateAsync();
        var one = (await r.AddAsync(r.Anna, "one")).Id!.Value;
        var two = (await r.AddAsync(r.Anna, "two")).Id!.Value;
        var three = (await r.AddAsync(r.Anna, "three")).Id!.Value;
        var four = (await r.AddAsync(r.Anna, "four")).Id!.Value;
        var broken = (await r.Store.GetAsync(r.Anna, "google", two, Ct))!;
        Assert.True(await r.Store.SetStateAsync(r.Anna, "google", two, broken.Generation, OutsideState.NeedsReconnect, "invalid_grant", Ct));

        Assert.True(await r.Store.ForgetAsync(r.Anna, "google", three, Ct));                                  // not the default: nothing moves
        Assert.Equal(["*one", "two", "four"], await r.LabelsAsync(r.Anna));
        Assert.True(await r.Store.ForgetAsync(r.Anna, "google", Ct));                                          // the default: "two" is older but broken
        Assert.Equal(["two", "*four"], await r.LabelsAsync(r.Anna));
        Assert.True(await r.Store.ForgetAsync(r.Anna, "google", four, Ct));                                    // only a broken one is left: it is the default
        Assert.Equal(["*two"], await r.LabelsAsync(r.Anna));
        Assert.Equal("refresh-two", (await r.Store.GetAsync(r.Anna, "google", Ct))!.RefreshToken);

        // each token that went is queued, none of the one that stayed
        r.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(["refresh-four", "refresh-one", "refresh-three"], (await r.Store.DueRevokesAsync(10, Ct)).Select(d => d.Token).Order());
        Assert.False(await r.Store.ForgetAsync(r.Anna, "google", one, Ct));
    }

    [Fact]
    public async Task A_deleted_person_queues_the_token_of_every_account()
    {
        await using var r = await Rig.CreateAsync();
        await r.AddAsync(r.Ben, "one");
        await r.AddAsync(r.Ben, "two");
        Assert.Equal(1, await new UserStore(r.Db.Data, new SecretBox(TestKeys.Key)).DeleteAsync(r.Ben, Ct));
        r.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(["refresh-one", "refresh-two"], (await r.Store.DueRevokesAsync(10, Ct)).Select(d => d.Token).Order());
        Assert.Equal(0, await r.Db.ScalarAsync<long>("select count(*) from outside_accounts"));
    }
}
