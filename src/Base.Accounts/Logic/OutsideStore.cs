using System.Security.Cryptography;
using System.Text;
using Base.Core;
using Base.Data;
using Npgsql;

namespace Base.Accounts;

/// <summary>The waits and hashes of the outside accounts, as pure functions so a test can check them without a clock or a database.</summary>
public static class OutsideRules
{
    /// <summary>A flow lives ten minutes and is used once.</summary>
    public static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);

    /// <summary>A token that the provider never answered for is dropped after a week (a provider expires unused tokens too).</summary>
    public static readonly TimeSpan RevokeKeep = TimeSpan.FromDays(7);

    /// <summary>A second 401 within this time of the first, on the token made after it, ends the connection (<c>needs_reconnect</c>).</summary>
    public static readonly TimeSpan SecondRejection = TimeSpan.FromMinutes(10);

    /// <summary>The wait before the next try of a revoke after <paramref name="attempts"/> failed ones: a minute, doubling up to an hour.</summary>
    public static TimeSpan Backoff(int attempts) =>
        attempts <= 1 ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(Math.Min(60, 1L << Math.Min(attempts - 1, 6)));

    /// <summary>The hash of a session id the flow is bound to (never the cookie value): only the session that began a connect may finish it.</summary>
    public static string SessionHash(Guid sessionId) => ConnectRules.Hash("outside-session:" + sessionId.ToString("D"));

    /// <summary>The hash a state is stored by (256 random bits, so a fast hash is enough).</summary>
    public static string StateHash(string state) => ConnectRules.Hash(state);

    /// <summary>True only when the scopes the provider granted are exactly the ones asked for (as sets): more is refused and revoked, less cannot do what the app needs.</summary>
    public static bool ScopesMatch(string granted, IEnumerable<string> asked) =>
        granted.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal).SetEquals(asked);
}

/// <summary>
/// The tables of the outside accounts (migration 013, decision 367): the installation's clients, the flows under way, the connections of the people and the queue of tokens to revoke. Every token, code, verifier and client secret enters the database only
/// sealed by the <see cref="SecretBox"/> (the key is not in the database), bound to the person's id (the client secret to its provider), so a copy of the tables opens nothing and a value moved to another person's row does not open there. A state enters
/// only as a hash. Nothing here makes a network call.
/// </summary>
public sealed class OutsideStore(NpgsqlDataSource db, SecretBox box, TimeProvider clock)
{
    /// <summary>The owner id a provider's client secret is sealed for (a hash of the purpose and the provider).</summary>
    public static Guid ClientOwner(string provider) => new(SHA256.HashData(Encoding.UTF8.GetBytes("outside-client|" + provider))[..16]);

    private string Seal(string plain, Guid owner) => Convert.ToBase64String(box.Encrypt(plain, owner));

    /// <summary>The value, or null when it cannot be opened (another key, another owner, damaged): a lost token then fails the connection and never the server.</summary>
    private string? Open(string? stored, Guid owner)
    {
        if (stored is null) return null;
        try { return box.Decrypt(Convert.FromBase64String(stored), owner); }
        catch (FormatException) { return null; }
    }

    // ---------- the installation's client ----------

    public async Task<OutsideClientRow?> GetClientAsync(string provider, CancellationToken ct = default)
    {
        var rows = await db.QueryAsync("select client_id, secret_sealed from outside_clients where provider = $1", r => (Id: r.GetString(0), Sealed: r.GetString(1)), ct, provider);
        return rows.Count == 1 && Open(rows[0].Sealed, ClientOwner(provider)) is { } secret ? new OutsideClientRow(rows[0].Id, secret) : null;
    }

    public Task SetClientAsync(string provider, string clientId, string clientSecret, CancellationToken ct = default) =>
        db.ExecAsync("""
            insert into outside_clients (provider, client_id, secret_sealed) values ($1, $2, $3)
            on conflict (provider) do update set client_id = $2, secret_sealed = $3, updated_at = now()
            """, ct, provider, clientId, Seal(clientSecret, ClientOwner(provider)));

    /// <summary>Whether a client that is not a stand-in's (its id does not start with <c>standin-</c>) is stored: the stand-in refuses to start then.</summary>
    public async Task<bool> HasRealClientAsync(CancellationToken ct = default) =>
        await db.ScalarAsync<bool>("select exists (select 1 from outside_clients where client_id not like 'standin-%')", ct);

    // ---------- the flows ----------

    /// <summary>Starts a flow; a person's older flow of this provider and every flow that ran out go. The verifier is sealed for the person.</summary>
    public Task SaveFlowAsync(string provider, string stateHash, Guid userId, string sessionHash, string verifier, string redirectUri, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        return db.ExecAsync("""
            with purge as (delete from outside_flows where expires_at < $7 or (user_id = $3 and provider = $2))
            insert into outside_flows (state_hash, provider, user_id, session_hash, verifier_sealed, redirect_uri, created_at, expires_at) values ($1, $2, $3, $4, $5, $6, $7, $8)
            """, ct, stateHash, provider, userId, sessionHash, Seal(verifier, userId), redirectUri, now, now + OutsideRules.FlowLifetime);
    }

    /// <summary>The code that came back waits in the flow until the person's own session finishes it. Only an open flow of this provider without a code takes one; true when it was taken.</summary>
    public async Task<bool> SetFlowCodeAsync(string provider, string stateHash, string code, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var user = await db.ScalarAsync<Guid?>("select user_id from outside_flows where state_hash = $1 and provider = $2 and code_sealed is null and expires_at > $3", ct, stateHash, provider, now);
        if (user is not { } id) return false;
        return await db.ExecAsync("update outside_flows set code_sealed = $2 where state_hash = $1 and code_sealed is null and expires_at > $3", ct, stateHash, Seal(code, id), now) == 1;
    }

    /// <summary>Spends a flow: the state of the way back is used up on its first look, whatever comes of it.</summary>
    public Task SpendFlowAsync(string stateHash, CancellationToken ct = default) =>
        db.ExecAsync("delete from outside_flows where state_hash = $1", ct, stateHash);

    /// <summary>Takes (and deletes) the person's flow of this provider that was begun by THIS session, holds a code and is younger than ten minutes. Null when there is none.</summary>
    public async Task<OutsideFlowRow?> TakeFinishableFlowAsync(Guid userId, string provider, string sessionHash, CancellationToken ct = default)
    {
        var rows = await db.QueryAsync("""
            delete from outside_flows where state_hash = (
              select state_hash from outside_flows where user_id = $1 and provider = $2 and session_hash = $3 and code_sealed is not null and expires_at > $4 order by created_at desc limit 1)
            returning verifier_sealed, redirect_uri, code_sealed
            """, r => (Verifier: r.GetString(0), Redirect: r.GetString(1), Code: r.GetString(2)), ct, userId, provider, sessionHash, clock.GetUtcNow());
        if (rows.Count == 0) return null;
        var row = rows[0];
        return Open(row.Verifier, userId) is { } verifier && Open(row.Code, userId) is { } code ? new OutsideFlowRow(userId, provider, verifier, row.Redirect, code) : null;
    }

    // ---------- the connection of a person ----------

    private const string AccountColumns = "user_id, provider, account_label, refresh_sealed, access_sealed, access_expires_at, scopes, state, state_reason, connected_at, rejected_at";

    private OutsideAccountRow ReadAccount(NpgsqlDataReader r)
    {
        var id = r.GetGuid(0);
        return new(id, r.GetString(1), r.GetString(2), Open(r.TextOrNull(3), id), Open(r.TextOrNull(4), id), r.IsDBNull(5) ? null : r.Time(5), r.GetString(6), r.GetString(7), r.TextOrNull(8), r.Time(9), r.IsDBNull(10) ? null : r.Time(10));
    }

    /// <summary>The connection with its tokens opened. Server code only.</summary>
    public Task<OutsideAccountRow?> GetAsync(Guid userId, string provider, CancellationToken ct = default) =>
        db.FirstAsync($"select {AccountColumns} from outside_accounts where user_id = $1 and provider = $2", ReadAccount, ct, userId, provider);

    /// <summary>What a person may see, for a read service on the request's read connection: no token is read.</summary>
    public const string ViewSql = "select provider, account_label, scopes, state, state_reason, connected_at from outside_accounts where user_id = $1 and provider = $2";

    public static OutsideAccountView ReadView(NpgsqlDataReader r) =>
        new(r.GetString(0), true, r.GetString(1), r.GetString(2).Split(' ', StringSplitOptions.RemoveEmptyEntries), r.GetString(3), r.TextOrNull(4), r.Time(5));

    /// <summary>What there is to see when the person has no connection.</summary>
    public static OutsideAccountView NoView(string provider) => new(provider, false, null, [], "none", null, null);

    public async Task<OutsideAccountView> ViewAsync(Guid userId, string provider, CancellationToken ct = default) =>
        (await db.QueryAsync(ViewSql, ReadView, ct, userId, provider)).FirstOrDefault() ?? NoView(provider);

    /// <summary>The person who holds the account with this label at the provider, if any (one person per account).</summary>
    public Task<Guid?> HolderOfAsync(string provider, string label, CancellationToken ct = default) =>
        db.ScalarAsync<Guid?>("select user_id from outside_accounts where provider = $1 and lower(account_label) = lower($2)", ct, provider, label);

    /// <summary>
    /// Saves a finished connect. When the person had ANOTHER account at this provider, its token goes into the revoke queue in the same statement (the old grant is revoked, not just overwritten) and the new account starts fresh;
    /// for the same account the refresh token stays when the answer brought none. The unique label per provider refuses an account another person holds (a unique violation, 23505).
    /// </summary>
    public Task SaveAsync(Guid userId, string provider, string label, string? refreshToken, string accessToken, DateTimeOffset accessExpiresAt, string scopes, CancellationToken ct = default) =>
        db.ExecAsync("""
            with old as (select coalesce(refresh_sealed, access_sealed) as tok from outside_accounts where user_id = $1 and provider = $2 and lower(account_label) <> lower($3)),
                 q as (insert into outside_revoke_queue (user_id, provider, token_sealed, next_at, created_at) select $1, $2, tok, $8, $8 from old where tok is not null)
            insert into outside_accounts (user_id, provider, account_label, refresh_sealed, access_sealed, access_expires_at, scopes, state, connected_at)
            values ($1, $2, $3, $4, $5, $6, $7, 'connected', $8)
            on conflict (user_id, provider) do update set
              refresh_sealed = case when lower(outside_accounts.account_label) = lower($3) then coalesce($4, outside_accounts.refresh_sealed) else $4 end,
              connected_at = case when lower(outside_accounts.account_label) = lower($3) then outside_accounts.connected_at else $8 end,
              account_label = $3, access_sealed = $5, access_expires_at = $6, scopes = $7, state = 'connected', state_reason = null, rejected_at = null
            """, ct, userId, provider, label, refreshToken is null ? null : Seal(refreshToken, userId), Seal(accessToken, userId), accessExpiresAt, scopes, clock.GetUtcNow());

    public Task SaveAccessAsync(Guid userId, string provider, string accessToken, DateTimeOffset expiresAt, CancellationToken ct = default) =>
        db.ExecAsync("update outside_accounts set access_sealed = $3, access_expires_at = $4 where user_id = $1 and provider = $2 and state = 'connected' and refresh_sealed is not null", ct, userId, provider, Seal(accessToken, userId), expiresAt);

    /// <summary>The saved access token counts as run out: the next call for an access token refreshes it. Notes when, so a second 401 soon after can end the connection.</summary>
    public Task RejectAccessAsync(Guid userId, string provider, CancellationToken ct = default) =>
        db.ExecAsync("update outside_accounts set access_expires_at = null, rejected_at = $3 where user_id = $1 and provider = $2", ct, userId, provider, clock.GetUtcNow());

    public Task SetStateAsync(Guid userId, string provider, string state, string? reason, CancellationToken ct = default) =>
        db.ExecAsync("update outside_accounts set state = $3, state_reason = $4 where user_id = $1 and provider = $2", ct, userId, provider, state, reason);

    /// <summary>The SQL that forgets a connection: its token goes into the revoke queue FIRST, the person's open flow and the connection go, all in one statement.</summary>
    public const string ForgetSql = """
        with q as (insert into outside_revoke_queue (user_id, provider, token_sealed, next_at, created_at)
                   select user_id, provider, coalesce(refresh_sealed, access_sealed), $3, $3 from outside_accounts where user_id = $1 and provider = $2 and coalesce(refresh_sealed, access_sealed) is not null),
             f as (delete from outside_flows where user_id = $1 and provider = $2)
        delete from outside_accounts where user_id = $1 and provider = $2
        """;

    /// <summary>Forgets the connection (the token is queued for revoking, the rows go). True when there was one.</summary>
    public async Task<bool> ForgetAsync(Guid userId, string provider, CancellationToken ct = default) => await db.ExecAsync(ForgetSql, ct, userId, provider, clock.GetUtcNow()) > 0;

    /// <summary>The same inside a transaction of the caller, so an app can forget its own rows of the person and the connection in ONE transaction.</summary>
    public async Task<bool> ForgetAsync(SqlTx tx, Guid userId, string provider, CancellationToken ct = default) => await tx.ExecAsync(ForgetSql, ct, userId, provider, clock.GetUtcNow()) > 0;

    // ---------- the queue of tokens to revoke ----------

    /// <summary>A token that must die at the provider is queued first (a refused grant, a disconnect) and leaves the queue only when the provider has answered (<see cref="RevokeDoneAsync"/>).</summary>
    public Task QueueRevokeAsync(Guid userId, string provider, string token, CancellationToken ct = default) =>
        db.ExecAsync("insert into outside_revoke_queue (user_id, provider, token_sealed, next_at, created_at) values ($1, $2, $3, $4, $4)", ct, userId, provider, Seal(token, userId), clock.GetUtcNow());

    /// <summary>The rows whose time has come, tokens opened. A row that cannot be opened (another key) is dropped: there is nothing to revoke with.</summary>
    public async Task<List<OutsideRevokeRow>> DueRevokesAsync(int max, CancellationToken ct = default)
    {
        var rows = await db.QueryAsync("select id, user_id, provider, token_sealed, attempts from outside_revoke_queue where next_at <= $1 order by id limit $2",
            r => (Id: r.GetInt64(0), User: r.GetGuid(1), Provider: r.GetString(2), Token: r.GetString(3), Attempts: r.GetInt32(4)), ct, clock.GetUtcNow(), max);
        var open = new List<OutsideRevokeRow>();
        foreach (var r in rows)
            if (Open(r.Token, r.User) is { Length: > 0 } token) open.Add(new(r.Id, r.User, r.Provider, token, r.Attempts));
            else await RevokeDoneAsync(r.Id, ct);
        return open;
    }

    public Task RevokeDoneAsync(long id, CancellationToken ct = default) => db.ExecAsync("delete from outside_revoke_queue where id = $1", ct, id);

    /// <summary>The provider did not answer: the next try is later, doubling from a minute up to an hour (<see cref="OutsideRules.Backoff"/>).</summary>
    public Task RevokeFailedAsync(long id, int attempts, CancellationToken ct = default) =>
        db.ExecAsync("update outside_revoke_queue set attempts = $2, next_at = $3 where id = $1", ct, id, attempts + 1, clock.GetUtcNow() + OutsideRules.Backoff(attempts + 1));

    /// <summary>The last resort: a row the provider never answered for in a week is dropped.</summary>
    public Task PurgeRevokeQueueAsync(CancellationToken ct = default) =>
        db.ExecAsync("delete from outside_revoke_queue where created_at < $1", ct, clock.GetUtcNow() - OutsideRules.RevokeKeep);
}
