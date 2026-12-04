using Base.Accounts;
using Base.Core;
using Npgsql;

namespace Base.Tests;

/// <summary>
/// The tables of the outside accounts (decision 367) against a real PostgreSQL: the state only as a hash, a flow used once and for ten minutes, sealed values bound to their person, one account per person and one person per account, the queue of tokens
/// to revoke (kept until the provider answered, a trigger for a deleted person). The pure waits are checked without a database.
/// </summary>
public class OutsideStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Rig : IAsyncDisposable
    {
        public required TestDb Db;
        public required ManualTime Clock;
        public required OutsideStore Store;
        public required SecretBox Box;
        public required UserStore Users;
        public required Guid Anna, Ben;

        public static async Task<Rig> CreateAsync()
        {
            var db = await TestDb.CreateAsync();
            var clock = new ManualTime(DateTimeOffset.UtcNow);
            var box = new SecretBox(TestKeys.Key);
            var users = new UserStore(db.Data, box);
            var anna = await users.CreateAsync("anna", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["admin"], replacePending: false, Ct);
            var ben = await users.CreateAsync("ben", "!no-password-matches-this", "made-up-secret", confirmed: true, [], ["member"], replacePending: false, Ct);
            return new Rig { Db = db, Clock = clock, Box = box, Users = users, Store = new OutsideStore(db.Data, box, clock), Anna = anna.Id, Ben = ben.Id };
        }

        public Task<T> Scalar<T>(string sql, params object?[] args) => Db.ScalarAsync<T>(sql, args);

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    // ---- pure ----

    [Fact]
    public void A_revoke_waits_a_minute_and_doubles_up_to_an_hour()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), OutsideRules.Backoff(1));
        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60, 60], Enumerable.Range(1, 9).Select(n => (int)OutsideRules.Backoff(n).TotalMinutes));
        Assert.Equal(TimeSpan.FromHours(1), OutsideRules.Backoff(10_000));
        Assert.Equal(TimeSpan.FromDays(7), OutsideRules.RevokeKeep);
    }

    [Fact]
    public void The_granted_scopes_must_be_exactly_the_asked_ones()
    {
        Assert.True(OutsideRules.ScopesMatch("a b", ["b", "a"]));
        Assert.True(OutsideRules.ScopesMatch("a", ["a"]));
        Assert.False(OutsideRules.ScopesMatch("a b", ["a"]));          // more than asked
        Assert.False(OutsideRules.ScopesMatch("a", ["a", "b"]));       // less than asked
        Assert.False(OutsideRules.ScopesMatch("", ["a"]));             // none said: refused, fail closed
    }

    [Fact]
    public void A_session_hash_and_a_state_hash_do_not_give_the_value_back_and_differ_per_session()
    {
        var one = Guid.NewGuid();
        Assert.NotEqual(OutsideRules.SessionHash(one), OutsideRules.SessionHash(Guid.NewGuid()));
        Assert.Equal(OutsideRules.SessionHash(one), OutsideRules.SessionHash(one));
        Assert.DoesNotContain(one.ToString("D"), OutsideRules.SessionHash(one));
        Assert.Equal(64, OutsideRules.StateHash("state").Length);
    }

    // ---- the flow ----

    [Fact]
    public async Task A_state_is_stored_only_as_a_hash_the_verifier_and_the_code_sealed_and_a_flow_works_once()
    {
        await using var r = await Rig.CreateAsync();
        var state = ConnectRules.NewState();
        var verifier = ConnectRules.NewVerifier();
        var session = OutsideRules.SessionHash(Guid.NewGuid());
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash(state), r.Anna, session, verifier, "http://localhost/outside/google/callback", Ct);
        Assert.Equal(0, await r.Scalar<long>("select count(*) from outside_flows where state_hash = $1", state));       // never the state itself
        Assert.DoesNotContain(verifier, await r.Scalar<string>("select verifier_sealed from outside_flows"));
        // a code arrives once; a second look (a replay) finds no open flow without a code
        Assert.True(await r.Store.SetFlowCodeAsync("google", OutsideRules.StateHash(state), "the-code-0001", Ct));
        Assert.False(await r.Store.SetFlowCodeAsync("google", OutsideRules.StateHash(state), "the-code-0002", Ct));
        Assert.DoesNotContain("the-code-0001", await r.Scalar<string>("select code_sealed from outside_flows"));
        // another provider's callback does not take it
        var other = ConnectRules.NewState();
        await r.Store.SaveFlowAsync("other", OutsideRules.StateHash(other), r.Ben, session, verifier, "http://localhost/outside/other/callback", Ct);
        Assert.False(await r.Store.SetFlowCodeAsync("google", OutsideRules.StateHash(other), "x", Ct));
        // the finish: only the session that began it, only the person it belongs to, and only once
        Assert.Null(await r.Store.TakeFinishableFlowAsync(r.Anna, "google", OutsideRules.SessionHash(Guid.NewGuid()), Ct));
        Assert.Null(await r.Store.TakeFinishableFlowAsync(r.Ben, "google", session, Ct));
        var flow = await r.Store.TakeFinishableFlowAsync(r.Anna, "google", session, Ct);
        Assert.Equal(("the-code-0001", verifier), (flow!.Code, flow.Verifier));
        Assert.Null(await r.Store.TakeFinishableFlowAsync(r.Anna, "google", session, Ct));
    }

    [Fact]
    public async Task A_flow_runs_out_after_ten_minutes_and_a_new_one_of_the_same_person_replaces_the_old()
    {
        await using var r = await Rig.CreateAsync();
        var session = OutsideRules.SessionHash(Guid.NewGuid());
        var state = ConnectRules.NewState();
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash(state), r.Anna, session, "v", "http://localhost/cb", Ct);
        r.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.True(await r.Store.SetFlowCodeAsync("google", OutsideRules.StateHash(state), "c", Ct));
        r.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(await r.Store.TakeFinishableFlowAsync(r.Anna, "google", session, Ct));         // eleven minutes: gone
        var late = ConnectRules.NewState();
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash(late), r.Anna, session, "v", "http://localhost/cb", Ct);
        r.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.False(await r.Store.SetFlowCodeAsync("google", OutsideRules.StateHash(late), "c", Ct));
        // one open flow per person and provider
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash("first"), r.Anna, session, "v", "http://localhost/cb", Ct);
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash("second"), r.Anna, session, "v", "http://localhost/cb", Ct);
        Assert.Equal(1, await r.Scalar<long>("select count(*) from outside_flows"));
    }

    // ---- sealed values ----

    [Fact]
    public async Task Sealed_values_open_for_their_person_only_and_the_client_secret_for_its_provider()
    {
        await using var r = await Rig.CreateAsync();
        await r.Store.SaveAsync(r.Anna, "google", "anna@example.com", "refresh-token-value", "access-token-value", r.Clock.GetUtcNow().AddHours(1), "scope-a", Ct);
        var refresh = await r.Scalar<string>("select refresh_sealed from outside_accounts");
        var access = await r.Scalar<string>("select access_sealed from outside_accounts");
        Assert.DoesNotContain("refresh-token-value", refresh);
        Assert.DoesNotContain("access-token-value", access);
        Assert.Equal("refresh-token-value", r.Box.Decrypt(Convert.FromBase64String(refresh), r.Anna));
        Assert.Null(r.Box.Decrypt(Convert.FromBase64String(refresh), r.Ben));                      // copied into another person's row: it does not open
        // the same value in Ben's row reads as a lost token, never as Anna's
        await r.Db.ExecAsync("insert into outside_accounts (user_id, provider, account_label, refresh_sealed, access_sealed) values ($1, 'google', 'ben@example.com', $2, $3)", r.Ben, refresh, access);
        var ben = await r.Store.GetAsync(r.Ben, "google", Ct);
        Assert.Null(ben!.RefreshToken);
        Assert.False(ben.Usable);
        Assert.Equal("refresh-token-value", (await r.Store.GetAsync(r.Anna, "google", Ct))!.RefreshToken);
        // the client secret is bound to its provider
        await r.Store.SetClientAsync("google", "client-id.example", "client-secret-value", Ct);
        var secret = await r.Scalar<string>("select secret_sealed from outside_clients");
        Assert.DoesNotContain("client-secret-value", secret);
        Assert.Null(r.Box.Decrypt(Convert.FromBase64String(secret), OutsideStore.ClientOwner("other")));
        Assert.Equal("client-secret-value", (await r.Store.GetClientAsync("google", Ct))!.ClientSecret);
        Assert.True(await r.Store.HasRealClientAsync(Ct));
        await r.Store.SetClientAsync("google", "standin-client", "x", Ct);
        Assert.False(await r.Store.HasRealClientAsync(Ct));
    }

    // ---- one account per person, one person per account ----

    [Fact]
    public async Task One_account_per_person_per_provider_and_one_person_per_account()
    {
        await using var r = await Rig.CreateAsync();
        var until = r.Clock.GetUtcNow().AddHours(1);
        await r.Store.SaveAsync(r.Anna, "google", "Account-One", "refresh-one", "access-one", until, "s", Ct);
        // the same label (any case) for another person is refused by the table, and the holder is found
        Assert.Equal(r.Anna, await r.Store.HolderOfAsync("google", "account-one", Ct));
        var e = await Assert.ThrowsAsync<PostgresException>(() => r.Store.SaveAsync(r.Ben, "google", "ACCOUNT-ONE", "refresh-x", "access-x", until, "s", Ct));
        Assert.Equal("23505", e.SqlState);
        await r.Store.SaveAsync(r.Ben, "other", "Account-One", "refresh-b", "access-b", until, "s", Ct);     // another provider: another namespace
        // the same account again keeps the refresh token when the answer brought none, and nothing is queued
        await r.Store.SaveAsync(r.Anna, "google", "account-one", null, "access-two", until, "s", Ct);
        Assert.Equal("refresh-one", (await r.Store.GetAsync(r.Anna, "google", Ct))!.RefreshToken);
        Assert.Equal(0, await r.Scalar<long>("select count(*) from outside_revoke_queue"));
        // another account for the same person replaces the row and queues the old grant in the same statement
        await r.Store.SaveAsync(r.Anna, "google", "account-two", "refresh-two", "access-three", until, "s", Ct);
        Assert.Equal(1, await r.Scalar<long>("select count(*) from outside_accounts where provider = 'google'"));
        var due = await r.Store.DueRevokesAsync(10, Ct);
        Assert.Equal(["refresh-one"], due.Select(d => d.Token));
        Assert.Equal("refresh-two", (await r.Store.GetAsync(r.Anna, "google", Ct))!.RefreshToken);
    }

    // ---- the queue ----

    [Fact]
    public async Task Forgetting_a_connection_queues_the_token_first_and_deletes_the_rows_in_one_statement()
    {
        await using var r = await Rig.CreateAsync();
        await r.Store.SaveAsync(r.Anna, "google", "a@example.com", "refresh-one", "access-one", r.Clock.GetUtcNow().AddHours(1), "s", Ct);
        await r.Store.SaveFlowAsync("google", OutsideRules.StateHash("s"), r.Anna, "h", "v", "http://localhost/cb", Ct);
        Assert.True(await r.Store.ForgetAsync(r.Anna, "google", Ct));
        Assert.Equal(0, await r.Scalar<long>("select count(*) from outside_accounts"));
        Assert.Equal(0, await r.Scalar<long>("select count(*) from outside_flows"));
        Assert.Equal(["refresh-one"], (await r.Store.DueRevokesAsync(10, Ct)).Select(d => d.Token));
        Assert.DoesNotContain("refresh-one", await r.Scalar<string>("select token_sealed from outside_revoke_queue"));      // sealed in the queue too
        Assert.False(await r.Store.ForgetAsync(r.Anna, "google", Ct));                                                 // nothing left, nothing queued twice
        Assert.Equal(1, await r.Scalar<long>("select count(*) from outside_revoke_queue"));
    }

    [Fact]
    public async Task Deleting_a_person_queues_their_token_by_trigger_and_the_value_still_opens_for_the_worker()
    {
        await using var r = await Rig.CreateAsync();
        await r.Store.SaveAsync(r.Ben, "google", "b@example.com", "refresh-ben", "access-ben", r.Clock.GetUtcNow().AddHours(1), "s", Ct);
        Assert.Equal(1, await r.Users.DeleteAsync(r.Ben, Ct));
        Assert.Equal(0, await r.Scalar<long>("select count(*) from outside_accounts"));
        r.Clock.Advance(TimeSpan.FromSeconds(5));                                                  // the trigger stamps the database's own time
        var due = await r.Store.DueRevokesAsync(10, Ct);
        Assert.Equal(("google", "refresh-ben", r.Ben), (due.Single().Provider, due.Single().Token, due.Single().UserId));
    }

    [Fact]
    public async Task A_revoke_that_was_not_answered_stays_and_backs_off_a_done_one_leaves_and_a_week_old_one_is_dropped()
    {
        await using var r = await Rig.CreateAsync();
        await r.Store.QueueRevokeAsync(r.Anna, "google", "token-one", Ct);
        var row = (await r.Store.DueRevokesAsync(10, Ct)).Single();
        await r.Store.RevokeFailedAsync(row.Id, row.Attempts, Ct);
        Assert.Empty(await r.Store.DueRevokesAsync(10, Ct));                                     // backed off: not due yet
        r.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        var again = (await r.Store.DueRevokesAsync(10, Ct)).Single();
        Assert.Equal(1, again.Attempts);
        await r.Store.RevokeFailedAsync(again.Id, again.Attempts, Ct);
        r.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.Empty(await r.Store.DueRevokesAsync(10, Ct));                                     // the second wait is two minutes
        r.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = (await r.Store.DueRevokesAsync(10, Ct)).Single();
        await r.Store.RevokeDoneAsync(third.Id, Ct);
        Assert.Empty(await r.Store.DueRevokesAsync(10, Ct));
        // the last resort: a row older than a week goes, a younger one stays
        await r.Store.QueueRevokeAsync(r.Anna, "google", "token-two", Ct);
        r.Clock.Advance(TimeSpan.FromDays(6));
        await r.Store.QueueRevokeAsync(r.Anna, "google", "token-three", Ct);
        r.Clock.Advance(TimeSpan.FromDays(2));
        await r.Store.PurgeRevokeQueueAsync(Ct);
        Assert.Equal(["token-three"], (await r.Store.DueRevokesAsync(10, Ct)).Select(d => d.Token));
    }
}
