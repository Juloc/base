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
}
