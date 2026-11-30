using Base.Core;
using Base.Data;

namespace Base.Service;

/// <summary>
/// One per request, made by the framework (scoped in DI). It resolves the caller once, owns the request's read scope and counts what the request
/// asked for. Pages and the JSON door both call services through it, so both are checked and counted the same way.
/// </summary>
public sealed class RequestScope(DataSources data, ICallerReader callers, Permissions permissions) : IAsyncDisposable
{
    private bool _resolved;

    public Caller? Caller { get; private set; }
    public SqlScope Sql { get; } = new(data.Read);
    public int ServiceCalls { get; private set; }
    public int Trips => Sql.Trips;
    public int Statements => Sql.Statements;
    public TimeSpan DbTime => Sql.DbTime;

    /// <summary>The caller of the session token; asked once, the answer is kept. No token means no caller and no trip.</summary>
    public async ValueTask<Caller?> ResolveCallerAsync(string? sessionToken, CancellationToken ct)
    {
        if (_resolved) return Caller;
        _resolved = true;
        if (!string.IsNullOrEmpty(sessionToken)) Caller = await callers.ReadAsync(Sql, sessionToken, ct);
        return Caller;
    }

    public bool Allows(string permission) => Caller is { } c && permissions.Has(c.Role, permission);

    public ValueTask<Result<TOut>> Run<TIn, TOut>(Service<TIn, TOut> service, TIn input, CancellationToken ct)
    {
        var info = service.Info;
        if (Caller is not { } caller) return ValueTask.FromResult<Result<TOut>>(Error.Unauthorized());
        if (!permissions.Has(caller.Role, info.Permission)) return ValueTask.FromResult<Result<TOut>>(Error.Forbidden());
        if (info.Op == Op.Write) throw new NotSupportedException("step 2");
        ServiceCalls++;
        return service.Execute(new Call<TIn>(input, caller, Sql, ct));
    }

    public ValueTask DisposeAsync() => Sql.DisposeAsync();
}
