using Base.Data;
using Base.Service;
using Npgsql;

namespace Base.Web;

/// <summary>What was answered to an action, kept so a repeat gets the same.</summary>
internal sealed record OfflineStored(string State, string? Code);

/// <summary>The server's memory of the offline sets (migration Base.Web 012). Every statement names the person, but the one that asks by the random id of a device.</summary>
internal sealed class OfflineStore(NpgsqlDataSource db, TimeProvider clock)
{
    public static readonly TimeSpan KeepActions = TimeSpan.FromDays(30), KeepDevices = TimeSpan.FromDays(60);
    private const int MostDevices = 20;

    public async Task<OfflineStored?> FindAsync(Guid user, Guid id, CancellationToken ct) =>
        (await db.QueryAsync("select state, code from offline_actions where user_id = $1 and id = $2", static r => new OfflineStored(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)), ct, user, id)).FirstOrDefault();

    /// <summary>Takes the number inside the write's transaction, false when it is taken (a repeat). The state is written by <see cref="AnsweredAsync"/> in the same transaction.</summary>
    public async ValueTask<bool> ClaimAsync(SqlTx tx, Guid user, Guid id, string set, Guid device, CancellationToken ct) =>
        await tx.ExecAsync("insert into offline_actions (user_id, id, set_name, device, state, received) values ($1, $2, $3, $4, 'done', $5) on conflict do nothing", ct, user, id, set, device, clock.GetUtcNow()) == 1;

    public async ValueTask AnsweredAsync(SqlTx tx, Guid user, Guid id, string state, string? code, CancellationToken ct) =>
        await tx.ExecAsync("update offline_actions set state = $3, code = $4 where user_id = $1 and id = $2", ct, user, id, state, code);

    /// <summary>The answer of an action that never reached the database (refused before its transaction, or rolled back).</summary>
    public Task DroppedAsync(Guid user, Guid id, string set, Guid device, string code, CancellationToken ct) =>
        db.ExecAsync("insert into offline_actions (user_id, id, set_name, device, state, code, received) values ($1, $2, $3, $4, 'dropped', $5, $6) on conflict do nothing", ct, user, id, set, device, code, clock.GetUtcNow());

    /// <summary>The version the row had before (as the person saw it) and has now, for an action that changed it.</summary>
    public Task ResultAsync(Guid user, Guid id, string row, string declared, string resulting, CancellationToken ct) =>
        db.ExecAsync("update offline_actions set row_id = $3, declared = $4, resulting = $5 where user_id = $1 and id = $2", ct, user, id, row, declared, resulting);

    /// <summary>Whether this device's own action took the row from the version <paramref name="declared"/> to <paramref name="current"/>.</summary>
    public async Task<bool> OwnChangeAsync(Guid user, Guid device, string set, string row, string declared, string current, CancellationToken ct) =>
        await db.ScalarAsync<bool>("select exists (select 1 from offline_actions where user_id = $1 and device = $2 and set_name = $3 and row_id = $4 and declared = $5 and resulting = $6)", ct, user, device, set, row, declared, current);

    public async Task SeenAsync(Guid user, Guid device, CancellationToken ct)
    {
        await db.ExecAsync("insert into offline_devices (device, user_id, seen) values ($1, $2, $3) on conflict (device) do update set user_id = excluded.user_id, seen = excluded.seen", ct, device, user, clock.GetUtcNow());
        await db.ExecAsync("delete from offline_devices where user_id = $1 and device not in (select device from offline_devices where user_id = $1 order by seen desc limit $2)", ct, user, MostDevices);
    }

    /// <summary>Whether the last person who read on this device is blocked or deleted.</summary>
    public async Task<bool> GoneAsync(Guid device, CancellationToken ct) =>
        await db.ScalarAsync<bool>("select exists (select 1 from offline_devices d left join users u on u.id = d.user_id where d.device = $1 and (d.user_id is null or u.state = 'blocked'))", ct, device);

    /// <summary>Removes what is older than it is kept. How many rows.</summary>
    public async Task<int> PurgeAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.ExecAsync("delete from offline_actions where received < $1", ct, now - KeepActions) + await db.ExecAsync("delete from offline_devices where seen < $1", ct, now - KeepDevices);
    }
}
