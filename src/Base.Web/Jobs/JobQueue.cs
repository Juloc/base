using System.Text.Json;
using Base.Core;
using Base.Data;
using Base.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Base.Web;

/// <summary>What a kind of job is (decision 626): its name, how many tries it gets, how many workers take it at once and the class that handles it.</summary>
public sealed record JobHandlerRegistration(string Kind, int MaxAttempts, int Parallel, Type HandlerType);

/// <summary>The class that does the work of one kind of job (decision 626). A singleton: it keeps no state of a job. It throws to say the try failed; it never logs the payload.</summary>
public interface IJobHandler
{
    Task HandleAsync(JobRun job, CancellationToken ct);
}

/// <summary>A worker's job was taken from it (its lease ran out and another worker has it, or the row is gone). Thrown by <see cref="JobLease.FenceAsync"/>; the worker drops the job without touching it.</summary>
public sealed class JobLeaseLostException(Guid job) : Exception("The lease of the job is no longer current.")
{
    public Guid Job { get; } = job;
}

/// <summary>
/// The lease a worker holds on a job (decision 626). <see cref="FenceAsync"/> goes into every write of the handler's own transaction: it throws when the lease is no longer this worker's, so a worker that was slow, paused or presumed dead cannot write after another has taken the job.
/// The row is locked FOR SHARE until the transaction ends, so no other worker can take the job between the check and the commit; the lease counts as current until somebody takes it, an expiry that nobody used does not make it stale.
/// </summary>
public sealed class JobLease
{
    internal JobLease(Guid job, Guid lease) => (JobId, Token) = (job, lease);

    public Guid JobId { get; }

    internal Guid Token { get; }

    private volatile bool _lost;

    /// <summary>Whether the renewal found the lease gone while the handler was running (the handler's token is cancelled then).</summary>
    public bool Lost => _lost;

    internal void MarkLost() => _lost = true;

    /// <summary>Throws <see cref="JobLeaseLostException"/> unless the job is still running under this lease; call it first in a write transaction of the handler.</summary>
    public async ValueTask FenceAsync(SqlTx tx, CancellationToken ct = default)
    {
        var held = await tx.QueryAsync("select 1 from base_jobs where id = $1 and lease = $2 and state = 'running' for share", static r => r.GetInt32(0), ct, JobId, Token);
        if (held.Count != 1) throw new JobLeaseLostException(JobId);
    }
}

/// <summary>
/// What a handler gets for one try (decision 626). The payload is the caller's content: read it, never log it. <see cref="CallAsync"/> runs a service the way the job is meant to: as the job's person when it has one (<see cref="SystemCalls.RunAsAsync{TIn, TOut}"/>), else as the system
/// (<see cref="SystemCalls.RunAsync{TIn, TOut}"/>).
/// </summary>
public sealed class JobRun
{
    private readonly SystemCalls _calls;
    private readonly string _payload;

    internal JobRun(Guid id, string kind, string key, Guid? personId, string payload, int attempt, int maxAttempts, JobLease lease, SystemCalls calls) =>
        (Id, Kind, Key, PersonId, _payload, Attempt, MaxAttempts, Lease, _calls) = (id, kind, key, personId, payload, attempt, maxAttempts, lease, calls);

    public Guid Id { get; }
    public string Kind { get; }
    public string Key { get; }
    public Guid? PersonId { get; }

    /// <summary>The number of this try, from 1.</summary>
    public int Attempt { get; }
    public int MaxAttempts { get; }
    public JobLease Lease { get; }

    /// <summary>The payload as the caller put it in.</summary>
    public T? Payload<T>() => JsonSerializer.Deserialize<T>(_payload);

    /// <summary>Runs a service as the job's person, or as the system when the job has none. A write service is fenced by the lease: its own transaction checks <see cref="JobLease.FenceAsync"/> first, so a stale worker's write through a service is refused with <see cref="JobLeaseLostException"/> and rolled back. An error result is returned, not thrown (use <see cref="JobExtensions.OrThrow{T}"/> to fail the try on it).</summary>
    public ValueTask<Result<TOut>> CallAsync<TIn, TOut>(Service<TIn, TOut> service, TIn input, CancellationToken ct) =>
        PersonId is { } person ? _calls.RunAsAsync(person, service, input, ct, Lease.FenceAsync) : _calls.RunAsync(service, input, ct, Lease.FenceAsync);
}

/// <summary>A job a worker took (inside the queue and the workers).</summary>
internal sealed record TakenJob(Guid Id, string Key, Guid? PersonId, string Payload, int Attempt, int MaxAttempts, Guid Lease);

/// <summary>
/// The leased job queue (decision 626). <see cref="EnqueueAsync"/> puts a job into the caller's own write transaction; the workers (<see cref="JobWorkers"/>) take, run and finish it. Everything that says WHEN uses the app's <see cref="TimeProvider"/>.
/// A job is taken with <c>for update skip locked</c>: <c>queued</c> and due, or <c>running</c> with an expired lease (the worker that held it is presumed dead; that try counts as used). Each take sets a fresh lease; success is <c>done</c>, a fault is one more attempt and
/// <c>run_at</c> after the back-off (<see cref="JobBackoff"/>), and a job with no attempt left is <c>failed</c>. Nothing here logs a payload, a key or an exception text.
/// </summary>
public sealed class JobQueue
{
    private const int MaxPayload = 100_000;

    private readonly NpgsqlDataSource _db;
    private readonly Dictionary<string, JobHandlerRegistration> _kinds;
    private readonly JobOptions _options;
    private readonly TimeProvider _clock;

    public JobQueue(NpgsqlDataSource db, IEnumerable<JobHandlerRegistration> handlers, JobOptions options, TimeProvider clock)
    {
        var list = handlers.ToList();
        var twice = list.GroupBy(h => h.Kind).FirstOrDefault(g => g.Count() > 1);
        if (twice is not null) throw new InvalidOperationException($"The job kind '{twice.Key}' has two handlers.");
        (_db, _kinds, _options, _clock) = (db, list.ToDictionary(h => h.Kind), options, clock);
    }

    /// <summary>
    /// Puts a job into <paramref name="tx"/>, the caller's own write: it exists exactly when that write commits. Only one job is live (queued or running) for a kind and a key: a second call for the same pair makes no row and returns the id of the live one.
    /// <paramref name="payload"/> is serialized as json (at most 100 000 characters). <paramref name="runAt"/> null: as soon as possible. <paramref name="personId"/>: the person the handler runs its services as. Call <see cref="JobWake.Wake"/> after the commit to start it before the next poll.
    /// </summary>
    public async Task<Guid> EnqueueAsync(SqlTx tx, string kind, string key, object? payload = null, DateTimeOffset? runAt = null, Guid? personId = null, CancellationToken ct = default)
    {
        if (!_kinds.TryGetValue(kind, out var handler)) throw new ArgumentException($"No handler is registered for the job kind '{kind}'.", nameof(kind));
        if (string.IsNullOrEmpty(key) || key.Length > 200) throw new ArgumentException("A job's key is 1 to 200 characters.", nameof(key));
        var json = payload is null ? "{}" : JsonSerializer.Serialize(payload);
        if (json.Length > MaxPayload) throw new ArgumentException("The payload of a job is at most 100 000 characters.", nameof(payload));
        var now = _clock.GetUtcNow();
        for (var round = 0; round < 3; round++)
        {
            var made = await tx.QueryAsync("""
                insert into base_jobs (id, kind, key, person_id, payload, max_attempts, run_at, created_at, updated_at) values ($1, $2, $3, $4, $5::jsonb, $6, $7, $8, $8)
                on conflict (kind, key) where state in ('queued', 'running') do nothing returning id
                """, static r => r.GetGuid(0), ct, Ids.New(), kind, key, personId, json, handler.MaxAttempts, runAt ?? now, now);
            if (made.Count == 1) return made[0];
            var live = await tx.QueryAsync("select id from base_jobs where kind = $1 and key = $2 and state in ('queued', 'running')", static r => r.GetGuid(0), ct, kind, key);
            if (live.Count == 1) return live[0];          // else it finished between the two statements: make a new one
        }
        throw new InvalidOperationException("The live job of this key kept changing.");
    }

    /// <summary>Removes the jobs that are done and older than <see cref="JobOptions.KeepDone"/> (the timed job <c>base.jobs_sweep</c> calls it); a failed job stays, with its code, until the app removes it.</summary>
    public Task<int> SweepAsync(CancellationToken ct) =>
        _db.ExecAsync("delete from base_jobs where state = 'done' and updated_at < $1", ct, _clock.GetUtcNow() - _options.KeepDone);

    /// <summary>Takes the next job of a kind, or null: first a job whose lease ran out on its last attempt is failed, then one job is taken with a fresh lease and one more attempt.</summary>
    internal async Task<TakenJob?> TakeAsync(string kind, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        await using var tx = await SqlTx.BeginAsync(_db, ct);
        try
        {
            await tx.ExecAsync("""
                update base_jobs set state = 'failed', lease = null, lease_until = null, error_code = 'job.lease_lost', updated_at = $2
                where id in (select id from base_jobs where kind = $1 and state = 'running' and lease_until < $2 and attempts >= max_attempts for update skip locked)
                """, ct, kind, now);
            var lease = Guid.NewGuid();
            var taken = await tx.QueryAsync("""
                update base_jobs j set state = 'running', lease = $3, lease_until = $4, attempts = j.attempts + 1, updated_at = $2
                where j.id = (select id from base_jobs where kind = $1 and ((state = 'queued' and run_at <= $2) or (state = 'running' and lease_until < $2 and attempts < max_attempts)) order by run_at, created_at limit 1 for update skip locked)
                returning j.id, j.key, j.person_id, j.payload::text, j.attempts, j.max_attempts
                """, r => new TakenJob(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), lease), ct, kind, now, lease, now + _options.Lease);
            await tx.CommitAsync(ct);
            return taken.Count == 1 ? taken[0] : null;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>Extends the lease; false when the job is no longer this lease's (taken by another, or gone).</summary>
    internal async Task<bool> RenewAsync(TakenJob job, CancellationToken ct) =>
        await _db.ExecAsync("update base_jobs set lease_until = $3, updated_at = $4 where id = $1 and lease = $2 and state = 'running'", ct, job.Id, job.Lease, _clock.GetUtcNow() + _options.Lease, _clock.GetUtcNow()) == 1;

    /// <summary>Marks the job done, only while the lease is this one.</summary>
    internal async Task<bool> DoneAsync(TakenJob job, CancellationToken ct) =>
        await _db.ExecAsync("update base_jobs set state = 'done', lease = null, lease_until = null, error_code = null, updated_at = $3 where id = $1 and lease = $2 and state = 'running'", ct, job.Id, job.Lease, _clock.GetUtcNow()) == 1;

    /// <summary>A try failed: the job waits for the back-off for its next attempt, or is failed when there is none left. Only while the lease is this one.</summary>
    internal async Task<bool> FailedAsync(TakenJob job, string code, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        return await _db.ExecAsync("""
            update base_jobs set state = case when attempts >= max_attempts then 'failed' else 'queued' end, run_at = case when attempts >= max_attempts then run_at else $4 end,
                   lease = null, lease_until = null, error_code = $5, updated_at = $3
            where id = $1 and lease = $2 and state = 'running'
            """, ct, job.Id, job.Lease, now, now + JobBackoff.Delay(_options.RetryBase, _options.Grain, job.Attempt), code) == 1;
    }
}

/// <summary>
/// The workers of the queue (decision 626): for every kind with <see cref="JobHandlerRegistration.Parallel"/> workers; each takes one job at a time, renews its lease while the handler runs and finishes it. When there is nothing to take a worker sleeps
/// <see cref="JobOptions.QueuePoll"/> or until <see cref="JobWake.Wake"/>. One hosted service for all kinds; a test removes it by its type and calls <see cref="RunOneAsync"/> itself.
/// </summary>
public sealed class JobWorkers(JobQueue queue, IEnumerable<JobHandlerRegistration> handlers, IServiceProvider services, SystemCalls calls, JobOptions options, JobWake wake, TimeProvider clock, Microsoft.Extensions.Hosting.IHostApplicationLifetime? lifetime, Microsoft.Extensions.Logging.ILogger<JobWorkers> log)
    : Microsoft.Extensions.Hosting.BackgroundService
{
    /// <summary>The code of a try that failed with a fault that names no code of its own.</summary>
    public const string FailedCode = "job.failed";

    private readonly JobHandlerRegistration[] _kinds = [.. handlers];

    /// <summary>
    /// Takes one job of the kind and runs it: false when there was none. A fault of the handler is the end of that try (the job is queued again or failed), never an exception of this method; a cancelled <paramref name="ct"/> (the server stops) leaves the job running,
    /// its lease runs out and another worker takes it, which counts as an attempt.
    /// </summary>
    public async Task<bool> RunOneAsync(string kind, CancellationToken ct)
    {
        var reg = _kinds.Single(k => k.Kind == kind);
        var job = await queue.TakeAsync(kind, ct);
        if (job is null) return false;
        var lease = new JobLease(job.Id, job.Lease);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var renewing = RenewWhileAsync(job, lease, stop);
        string? code = null;
        try
        {
            var handler = (IJobHandler)services.GetRequiredService(reg.HandlerType);
            await handler.HandleAsync(new JobRun(job.Id, kind, job.Key, job.PersonId, job.Payload, job.Attempt, job.MaxAttempts, lease, calls), stop.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            if (e is JobLeaseLostException || (lease.Lost && e is OperationCanceledException)) lease.MarkLost();
            else
            {
                code = e is JobFailedException f ? f.Code : FailedCode;
                // never the payload, the key or what the exception said: they may hold what a person entered
                log.LogWarning("The job {Job} of kind {Kind} failed on try {Attempt} of {Max} with {Code} ({Type}).", job.Id, kind, job.Attempt, job.MaxAttempts, code, e.GetType().Name);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await renewing;
        }
        if (lease.Lost) { log.LogWarning("The job {Job} of kind {Kind} lost its lease; another worker has it.", job.Id, kind); return true; }
        var kept = code is null ? await queue.DoneAsync(job, CancellationToken.None) : await queue.FailedAsync(job, code, CancellationToken.None);
        if (!kept) log.LogWarning("The job {Job} of kind {Kind} lost its lease before it could be finished.", job.Id, kind);
        return true;
    }

    private async Task RenewWhileAsync(TakenJob job, JobLease lease, CancellationTokenSource stop)
    {
        try
        {
            while (true)
            {
                await Task.Delay(options.Lease / 3, clock, stop.Token);
                if (await queue.RenewAsync(job, stop.Token)) continue;
                lease.MarkLost();
                await stop.CancelAsync();          // the handler is told to stop: it no longer owns the job
                return;
            }
        }
        catch (OperationCanceledException) { /* the handler ended */ }
        catch (Exception e) { log.LogWarning("The lease of the job {Job} could not be renewed ({Type}).", job.Id, e.GetType().Name); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_kinds.Length == 0) return;
        try
        {
            await JobRunner.WaitForStartAsync(lifetime, stoppingToken);
            await Task.WhenAll(_kinds.SelectMany(k => Enumerable.Range(0, k.Parallel).Select(_ => Task.Run(() => WorkAsync(k.Kind, stoppingToken), stoppingToken))));
        }
        catch (OperationCanceledException) { /* the server stops */ }
    }

    private async Task WorkAsync(string kind, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var seen = wake.Version;
            var worked = false;
            try { worked = await RunOneAsync(kind, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { log.LogWarning("A worker of the job kind {Kind} could not take or finish a job ({Type}); it tries again.", kind, e.GetType().Name); }
            if (!worked) await wake.SleepAsync(options.QueuePoll, seen, clock, ct);
        }
    }
}

public static class JobQueueExtensions
{
    /// <summary>
    /// Registers the handler of a kind of job (decision 626): <typeparamref name="T"/> is made once by the container and does the work for every job of <paramref name="kind"/>. <paramref name="maxAttempts"/> tries (an expired lease counts), then the job is failed;
    /// <paramref name="parallel"/> workers take this kind at once.
    /// </summary>
    public static IServiceCollection AddJobHandler<T>(this IServiceCollection services, string kind, int maxAttempts, int parallel = 1) where T : class, IJobHandler
    {
        if (kind is null || !JobExtensions.Name().IsMatch(kind) || kind.Length > 60) throw new ArgumentException($"A job kind is lower case letters, digits, dot, underscore and dash, at most 60 ('{kind}').", nameof(kind));
        if (maxAttempts is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(maxAttempts), "A job gets 1 to 20 tries.");
        if (parallel is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(parallel), "A kind has 1 to 16 workers.");
        services.AddSingleton(new JobHandlerRegistration(kind, maxAttempts, parallel, typeof(T)));
        services.TryAddSingleton<T>();
        return services;
    }
}
