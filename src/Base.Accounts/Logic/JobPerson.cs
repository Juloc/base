using Base.Data;
using Base.Service;
using Npgsql;

namespace Base.Accounts;

/// <summary>
/// The person a job runs as (<see cref="SystemCalls.RunAsAsync{TIn, TOut}"/>, decision 724). The person counts only while they exist, are active and set up (the condition of a session, <see cref="AccessTokenStore.PersonUsable"/>); the caller carries their role of NOW,
/// <see cref="Via.Job"/>, no session (<see cref="Caller.SessionId"/> is empty), no form token and never a confirmation, so a step-up refuses it. The check inside a write (AUTH-12) looks at the person's own row and not at any session.
/// </summary>
internal static class JobPerson
{
    private const string Root = "{}";   // the path of a jsonb scalar itself: #>> '{}' gives a stored string as plain text

    private static readonly string CallerSql = $"""
        select u.id, coalesce(u.roles[1], ''), u.name,
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'lang'),
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'scheme'),
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'accent'),
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'zone'),
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'zone_device'),
               (select value #>> '{Root}' from user_settings where user_id = u.id and key = 'density')
        from users u
        where u.id = $1 and {AccessTokenStore.PersonUsable}
        """;

    // for share: a person who is blocked, changed or deleted at the same moment waits for this transaction (or we see the change), so the check cannot go stale before the commit (AUTH-12)
    private static readonly string HoldsSql = $"select 1 from users u where u.id = $1 and coalesce(u.roles[1], '') = $2 and {AccessTokenStore.PersonUsable} for share of u";

    private static Caller Read(NpgsqlDataReader r) =>
        new(UserId: r.GetGuid(0), Role: r.GetString(1), Name: r.GetString(2), Language: r.TextOrNull(3) ?? Caller.DefaultLanguage, Theme: r.TextOrNull(4) ?? Caller.DefaultTheme, Accent: r.TextOrNull(5),
            SessionId: Guid.Empty, FormToken: "", ViaHub: false, ConfirmedAt: null, Zone: r.TextOrNull(6) ?? Zones.Device, DeviceZone: r.TextOrNull(7),
            Via: Via.Job, Client: "job", Approved: false, ReadOnly: false, Density: r.TextOrNull(8));

    public static async ValueTask<Caller?> ReadAsync(SqlScope sql, Guid personId, CancellationToken ct)
    {
        var rows = await sql.QueryAsync(CallerSql, Read, ct, personId);
        return rows.Count == 1 ? rows[0] : null;
    }

    public static async ValueTask<bool> HoldsAsync(SqlTx tx, Caller caller, CancellationToken ct) =>
        (await tx.QueryAsync(HoldsSql, static r => r.GetInt32(0), ct, caller.UserId, caller.Role)).Count == 1;
}
