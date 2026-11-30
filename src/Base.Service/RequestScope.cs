using Base.Core;
using Base.Data;

namespace Base.Service;

/// <summary>
/// One per request, made by the framework (scoped in DI). It resolves the caller once, owns the request's read scope and counts what the request
/// asked for. Pages and the JSON door both call services through it, so both are checked and counted the same way.
/// The order of a call: the caller, the permission (in memory), the input, then a read on the one read connection or a write in its own transaction.
/// </summary>
public sealed class RequestScope(DataSources data, ICallerReader callers, ISessionGate gate, Permissions permissions) : IAsyncDisposable
{
    private bool _resolved;

    public Caller? Caller { get; private set; }

    /// <summary>The new value of the session cookie when the session was renewed while the caller was read; the page pipeline sends it back.</summary>
    public string? NewSessionToken { get; private set; }

    public SqlScope Sql { get; } = new(data.Read);
    public int ServiceCalls { get; private set; }
    public int Trips => Sql.Trips;
    public int Statements => Sql.Statements;
    public TimeSpan DbTime => Sql.DbTime;

    /// <summary>Trips and statements of the write transactions of this request (each write call has its own; see <see cref="SqlTx"/>).</summary>
    public int WriteTrips { get; private set; }
    public int WriteStatements { get; private set; }

    /// <summary>The caller of the session token; asked once, the answer is kept. No token means no caller and no trip.</summary>
    public async ValueTask<Caller?> ResolveCallerAsync(string? sessionToken, CancellationToken ct)
    {
        if (_resolved) return Caller;
        _resolved = true;
        if (string.IsNullOrEmpty(sessionToken)) return null;
        var read = await callers.ReadAsync(Sql, sessionToken, ct);
        Caller = read.Caller;
        NewSessionToken = read.NewToken;
        return Caller;
    }

    public bool Allows(string permission) => Caller is { } c && permissions.Has(c.Role, permission);

    public ValueTask<Result<TOut>> Run<TIn, TOut>(Service<TIn, TOut> service, TIn input, CancellationToken ct)
    {
        var info = service.Info;
        if (Caller is not { } caller) return ValueTask.FromResult<Result<TOut>>(Error.Unauthorized());
        if (!permissions.Has(caller.Role, info.Permission)) return ValueTask.FromResult<Result<TOut>>(Error.Forbidden());
        if (service.Check(input) is { } invalid) return ValueTask.FromResult<Result<TOut>>(invalid);
        ServiceCalls++;
        return info.Op == Op.Write ? RunWrite(service, input, caller, ct) : service.Execute(new Call<TIn>(input, caller, Sql, ct));
    }

    /// <summary>
    /// One call, one transaction: begin, check that the session and the role still hold (AUTH-12), run the service, then commit on a success and roll
    /// back on an error result or an exception.
    /// </summary>
    private async ValueTask<Result<TOut>> RunWrite<TIn, TOut>(Service<TIn, TOut> service, TIn input, Caller caller, CancellationToken ct)
    {
        await using var tx = await SqlTx.BeginAsync(data.Write, ct);
        try
        {
            Result<TOut> result;
            if (!await gate.HoldsAsync(tx, caller, ct)) result = Error.Unauthorized();
            else result = await service.Execute(new Call<TIn>(input, caller, tx, ct));
            if (result.Ok) await tx.CommitAsync(ct);
            else await tx.RollbackAsync();
            return result;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
        finally
        {
            WriteTrips += tx.Trips;
            WriteStatements += tx.Statements;
        }
    }

    public ValueTask DisposeAsync() => Sql.DisposeAsync();
}
