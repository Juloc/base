using Base.Core;
using Base.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Base.Accounts;

public enum ConnectRedeem { Ok, Invalid, Reused }

/// <summary>
/// What redeeming a code came to. <see cref="Known"/>: there was a row for the code (so the failure is worth a line in the history; a code nobody ever issued is not, an attacker would only fill the history). <see cref="Why"/> is a short
/// word for the history, never a value. <see cref="Revoked"/> is the app a replayed code took back.
/// </summary>
public sealed record ConnectRedeemResult(ConnectRedeem Outcome, ConnectRedeemed? Redeemed = null, bool Known = false, string? Why = null, ConnectedApp? Revoked = null);

/// <summary>
/// The connected apps and their one-time codes (tables <c>connected_apps</c>, <c>connect_codes</c>, CONTRACT-03). A code enters the database only as a hash, lives 60 seconds and works once. The key is made when the code is redeemed and enters the
/// database only as a hash. What a grant writes runs in the transaction of its write service (a method takes the <see cref="SqlTx"/>, SVC-01); redeeming and revoking are the work of Execute services and open a transaction of their own.
/// </summary>
public sealed class ConnectStore(NpgsqlDataSource db, TimeProvider clock)
{
    public const string Columns = "id, origin, name, return_uri, scopes, linked_at, revoked_at";

    public static ConnectedApp Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetFieldValue<string[]>(4), r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6));

    /// <summary>The statement that finds the connected app of an origin (case does not matter, the origin is lower case anyway).</summary>
    public const string ByOriginSql = $"select {Columns} from connected_apps where lower(origin) = lower($1)";

    // ---- the grant: inside the write's transaction ----

    /// <summary>
    /// Issues the one-time code of a grant: older codes of this origin go (an old code can never touch what a new grant makes), so do rows long past their end; then the new row is written. Only the hash of the code is stored.
    /// </summary>
    public async Task IssueCodeAsync(SqlTx tx, ConnectGrantInput grant, Guid userId, string codeHash, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await tx.ExecAsync("delete from connect_codes where lower(origin) = lower($1) or expires_at < $2", ct, grant.Request.Origin, now - ConnectRules.CodeRetention);
        await tx.ExecAsync("insert into connect_codes (hash, origin, name, return_uri, challenge, scopes, user_id, base_url, created_at, expires_at) values ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)", ct,
            codeHash, grant.Request.Origin, grant.Request.Name, grant.Request.Return, grant.Request.Challenge, grant.Scopes, userId, grant.Iss, now, now + ConnectRules.CodeLifetime);
    }

    // ---- the exchange: a transaction of its own ----

    /// <summary>
    /// Redeems a code in one transaction: the row is used up by one update (two simultaneous presentations do not both get it). A wrong verifier or return address uses the code up all the same. A code that was redeemed before and is shown again
    /// with its verifier AND its return address (proof that the presenter is the holder of the exchange, a real replay) takes back what it made, if that key is still the app's current one; anybody who only knows the code takes back nothing.
    /// </summary>
    public async Task<ConnectRedeemResult> RedeemAsync(string codeHash, string verifier, string canonicalReturn, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        string origin, name, ret, challenge, baseUrl; string[] scopes; Guid userId;
        await using (var cmd = conn.Cmd(tx, "update connect_codes set used = true, used_at = $2 where hash = $1 and not used and expires_at > $2 returning origin, name, return_uri, challenge, scopes, base_url, user_id", codeHash, now))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct))
            {
                await r.DisposeAsync();
                await using var find = conn.Cmd(tx, "select used, app_id, key_hash, challenge, return_uri from connect_codes where hash = $1", codeHash);
                await using var fr = await find.ExecuteReaderAsync(ct);
                if (!await fr.ReadAsync(ct)) return new ConnectRedeemResult(ConnectRedeem.Invalid);
                var wasUsed = fr.GetBoolean(0);
                var appId = fr.IsDBNull(1) ? (Guid?)null : fr.GetGuid(1);
                var keyHash = fr.TextOrNull(2);
                var proof = string.Equals(canonicalReturn, fr.GetString(4), StringComparison.Ordinal) && ConnectRules.VerifierMatches(verifier, fr.GetString(3));
                await fr.DisposeAsync();
                if (!wasUsed) return new ConnectRedeemResult(ConnectRedeem.Invalid, Known: true, Why: "expired");
                if (appId is not { } id || keyHash is null || !proof) return new ConnectRedeemResult(ConnectRedeem.Invalid, Known: true, Why: appId is null ? "failed earlier" : "used");
                var revoked = await Revoke(conn, tx, "update connected_apps set key_hash = null, revoked_at = $3 where id = $1 and key_hash = $2 returning " + Columns, ct, id, keyHash, now);
                await tx.CommitAsync(ct);
                return new ConnectRedeemResult(ConnectRedeem.Reused, Known: true, Why: "replayed", Revoked: revoked);
            }
            origin = r.GetString(0); name = r.GetString(1); ret = r.GetString(2); challenge = r.GetString(3); scopes = r.GetFieldValue<string[]>(4); baseUrl = r.GetString(5); userId = r.GetGuid(6);
        }
        // from here the code is used up, also when it is refused
        if (!string.Equals(canonicalReturn, ret, StringComparison.Ordinal) || !ConnectRules.VerifierMatches(verifier, challenge))
        {
            await tx.CommitAsync(ct);
            return new ConnectRedeemResult(ConnectRedeem.Invalid, Known: true, Why: "proof");
        }
        var key = ConnectRules.NewKey();
        var keyHashNew = ConnectRules.Hash(key);
        ConnectedApp app;
        await using (var up = conn.Cmd(tx, $"insert into connected_apps (id, origin, name, return_uri, scopes, key_hash, granted_by, linked_at) values ($1, $2, $3, $4, $5, $6, $7, $8) on conflict (lower(origin)) do update set name = excluded.name, return_uri = excluded.return_uri, scopes = excluded.scopes, key_hash = excluded.key_hash, granted_by = excluded.granted_by, linked_at = excluded.linked_at, revoked_at = null returning {Columns}",
            Ids.New(), origin, name, ret, scopes, keyHashNew, userId, now))
        await using (var ur = await up.ExecuteReaderAsync(ct))
        {
            await ur.ReadAsync(ct);
            app = Read(ur);
        }
        await using (var done = conn.Cmd(tx, "update connect_codes set app_id = $2, key_hash = $3 where hash = $1", codeHash, app.Id, keyHashNew)) await done.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return new ConnectRedeemResult(ConnectRedeem.Ok, new ConnectRedeemed(app.Id, scopes, key, baseUrl, app), Known: true);
    }

    private static async Task<ConnectedApp?> Revoke(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, CancellationToken ct, params object?[] args)
    {
        await using var cmd = conn.Cmd(tx, sql, args);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    /// <summary>Takes back the key of the app that holds it (the app unlinks itself): the hash is cleared and the time noted. Null when no live key matches.</summary>
    public async Task<ConnectedApp?> RevokeByKeyAsync(string key, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var app = await Revoke(conn, tx, "update connected_apps set key_hash = null, revoked_at = $2 where key_hash = $1 and revoked_at is null returning " + Columns, ct, ConnectRules.Hash(key), clock.GetUtcNow());
        await tx.CommitAsync(ct);
        return app;
    }
}

/// <summary>
/// What the app's own doors ask of a connected app's key (SEC-07, CONTRACT-03): a key of a connected app that is not revoked and holds a scope. Used inside the check of an <c>ApiDoor</c>
/// (<c>new ApiDoor("/api/things", ctx => connected.PassAsync(ctx, "things.read"), 4096)</c>): the door stays the app's own, this class only answers whether the bearer key is one this app gave. Wrong keys are counted per address like wrong
/// sign-ins (the same <see cref="LoginLimiter"/>), so a key cannot be guessed; a valid key that lacks the scope is a refusal and counts as nothing. It reads the database itself (it is the check of a door, not a service).
/// </summary>
public sealed class ConnectedApps(NpgsqlDataSource db, LoginLimiter limiter)
{
    private const string ItemKey = "base.connected-app";

    /// <summary>The bearer key of a request (<c>Authorization: Bearer …</c>), or null.</summary>
    public static string? BearerOf(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && header.Length > 7 && header.Length <= 200 ? header[7..].Trim() : null;
    }

    /// <summary>The connected app that holds this key (not revoked), whatever its scopes; null for any other value.</summary>
    public async ValueTask<ConnectedApp?> FindAsync(string? bearer, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(bearer) || bearer.Length > 200 || !bearer.StartsWith(ConnectRules.KeyPrefix, StringComparison.Ordinal)) return null;
        return (await db.QueryAsync($"select {ConnectStore.Columns} from connected_apps where key_hash = $1 and revoked_at is null", ConnectStore.Read, ct, ConnectRules.Hash(bearer))).FirstOrDefault();
    }

    /// <summary>The connected app that holds this key and the scope; null otherwise (a wrong key, a revoked one, a scope it does not hold).</summary>
    public async ValueTask<ConnectedApp?> CheckAsync(string? bearer, string scope, CancellationToken ct = default) =>
        await FindAsync(bearer, ct) is { } app && app.Scopes.Contains(scope, StringComparer.Ordinal) ? app : null;

    /// <summary>
    /// The check of a door: true when the request carries the key of a connected app with this scope. A blocked address (too many wrong keys) never passes, not even with a right key; a wrong key counts. The app that passed is
    /// available as <see cref="Current"/> for the rest of the request.
    /// </summary>
    public async ValueTask<bool> PassAsync(HttpContext ctx, string scope)
    {
        var key = LimitKey(ctx);
        if (limiter.Wait(key) > TimeSpan.Zero) return false;
        var app = await FindAsync(BearerOf(ctx.Request), ctx.RequestAborted);
        if (app is null) { limiter.Fail(key); return false; }
        if (!app.Scopes.Contains(scope, StringComparer.Ordinal)) return false;
        ctx.Items[ItemKey] = app;
        return true;
    }

    /// <summary>The connected app that passed <see cref="PassAsync"/> in this request, or null.</summary>
    public static ConnectedApp? Current(HttpContext ctx) => ctx.Items.TryGetValue(ItemKey, out var app) ? app as ConnectedApp : null;

    /// <summary>The key of the limiter for wrong keys of this client (its own bucket, apart from the sign-in's).</summary>
    public static string LimitKey(HttpContext ctx) => "ip:connect-key:" + (ctx.RequestServices.GetService<Base.Service.IClientReader>()?.Read(ctx).Address ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "?");
}
