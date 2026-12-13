using Base.Core;
using Base.Data;

namespace Base.Service;

/// <summary>
/// Runs a service outside a request (decision 724): for a timed job, a job of the queue or the start of the server. It goes through the SAME pipeline as <see cref="RequestScope"/> (it makes one scope per call): the input is checked, the permission is
/// looked at in memory, a read runs on the read connection and a write in its own transaction that the gate checks again, and the call and its trips are counted and told to the live listeners.
/// <para>
/// <see cref="RunAsync{TIn, TOut}"/> runs a service of <see cref="Area.System"/>: no person, no permission. <see cref="RunAsAsync{TIn, TOut}"/> runs a service of <see cref="Area.User"/> or <see cref="Area.Admin"/> as one person, with the role they have NOW
/// (read fresh, never remembered by the job) and <see cref="Via.Job"/>: no session; inside a write the gate checks that the person still exists, is not blocked and keeps the role.
/// </para>
/// <para>
/// Fail closed (<see cref="JobRule"/>): a job never runs a dangerous or critical service, a step-up, a service that spends a proof or one the tool door never offers; the call is refused with <c>job.refused</c> before anything is read. A service of another area
/// (public, door) is never run by a job. Nothing here maps an address: a <see cref="Area.System"/> service is never reachable from outside (SVC-01), and no reader of a request makes a <see cref="Via.Job"/> caller.
/// <c>beforeWrite</c> (optional) runs first inside the transaction of a <see cref="Op.Write"/> service, before its statements: the queue passes the fence of the worker's lease (<c>JobLease.FenceAsync</c>), so a stale worker cannot write through a service either; a read or execute service has no transaction of the framework and is not fenced. A fault of the service is not caught: the job that called decides (a timed job records it, the queue retries).
/// </para>
/// </summary>
public sealed class SystemCalls(DataSources data, ICallerReader callers, ISessionGate gate, Permissions permissions, TimeProvider? clock = null, WriteNotifier? notifier = null, IJobCallerReader? persons = null)
{
    /// <summary>Runs a service of the area <see cref="Area.System"/>.</summary>
    public async ValueTask<Result<TOut>> RunAsync<TIn, TOut>(Service<TIn, TOut> service, TIn input, CancellationToken ct, Func<SqlTx, CancellationToken, ValueTask>? beforeWrite = null)
    {
        if (service.Info.Area != Area.System || JobRule.RefusedBecause(service.GetType(), service.Info) is not null) return JobRule.Refused;
        await using var scope = Scope();
        scope.NextWrite = beforeWrite is null ? null : new WriteHooks(Fence: beforeWrite);
        return await scope.Run(service, input, ct);
    }

    /// <summary>
    /// Runs a service of the area <see cref="Area.User"/> or <see cref="Area.Admin"/> as a person. When the person is gone, blocked or not set up the answer is <c>job.person_gone</c> and nothing runs; a person whose role does not hold the service's permission gets
    /// <c>forbidden</c> as in a request.
    /// </summary>
    public async ValueTask<Result<TOut>> RunAsAsync<TIn, TOut>(Guid personId, Service<TIn, TOut> service, TIn input, CancellationToken ct, Func<SqlTx, CancellationToken, ValueTask>? beforeWrite = null)
    {
        if (service.Info.Area is not (Area.User or Area.Admin) || JobRule.RefusedBecause(service.GetType(), service.Info) is not null) return JobRule.Refused;
        if (persons is null) return new Error(ErrorKind.Unavailable, "job.no_persons", "This app cannot run a job as a person.");
        await using var scope = Scope();
        var caller = await persons.ReadAsync(scope.Sql, personId, ct);
        if (caller is null) return Error.Unauthorized("job.person_gone", "The person is gone, blocked or not set up.");
        scope.UseCaller(caller);
        scope.NextWrite = beforeWrite is null ? null : new WriteHooks(Fence: beforeWrite);
        return await scope.Run(service, input, ct);
    }

    private RequestScope Scope()
    {
        var scope = new RequestScope(data, callers, gate, permissions, clock, notifier);
        scope.SetClient(new ClientInfo("job", "job"));
        return scope;
    }
}
