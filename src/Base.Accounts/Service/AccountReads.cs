using Base.Core;
using Base.Data;
using Base.Service;

namespace Base.Accounts;

/// <summary>How many recovery codes of the person are left (AUTH-07): a number, never the codes.</summary>
public sealed class ReadRecoveryLeft : Service<None, int>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<int>> Run(Call<None> c) =>
        (int)(await c.Sql.QueryAsync(UserStore.RecoveryLeftSql, static r => r.GetInt64(0), c.Ct, c.UserId))[0];
}

/// <summary>
/// The devices of the person (AUTH-04): one row per session, the one of this request marked. Only the person's own sessions, by the statement itself (DATA-03): the id of the person is the caller's, never an input.
/// </summary>
public sealed class ReadDevices : Service<None, IReadOnlyList<SessionListItem>>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<IReadOnlyList<SessionListItem>>> Run(Call<None> c)
    {
        var current = c.Caller.SessionId;
        return await c.Sql.QueryAsync(SessionStore.ListSql, r => SessionStore.ReadItem(r, current), c.Ct, c.UserId);
    }
}

/// <summary>The newest entries of the person's own security history (AUTH-10): the name is the caller's, never an input. The limit is the page's; the statement clamps it.</summary>
public sealed class ReadHistory : Service<int, IReadOnlyList<AuditEntry>>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<IReadOnlyList<AuditEntry>>> Run(Call<int> c) =>
        await c.Sql.QueryAsync(AuditStore.ListForUserSql, AuditStore.Read, c.Ct, c.Caller.Name, Math.Clamp(c.In, 1, 200));
}
