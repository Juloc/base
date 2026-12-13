using System.Text.RegularExpressions;
using Base.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Base.Web;

/// <summary>A timed job (decision 625): a name, how often, and what it does. A job is data; the state lives in the table <c>base_job_state</c>.</summary>
/// <param name="Name">a short key, lower case (<c>import_plans</c>); one per job in the app</param>
/// <param name="Every">how often the job is due; zero: at every tick</param>
/// <param name="Run">what it does; it throws to say it failed (a service's error is turned into one with <see cref="JobExtensions.OrThrow{T}"/>)</param>
public sealed record TimedJob(string Name, TimeSpan Every, Func<IServiceProvider, CancellationToken, Task> Run);

/// <summary>A job that failed with a code of its own: that code (not the message) is what the table keeps as <c>error_code</c>. Thrown by <see cref="JobExtensions.OrThrow{T}"/>.</summary>
public sealed class JobFailedException(string code) : Exception("The job failed: " + code)
{
    /// <summary>A code (<c>a-z</c>, digits, dot, underscore, dash), never a text of the failure.</summary>
    public string Code { get; } = code;
}

public static partial class JobExtensions
{
    [GeneratedRegex("^[a-z][a-z0-9_.-]{0,59}\\z")]
    private static partial Regex CodeShape();

    /// <summary>Whether a text is a code that may be stored as <c>error_code</c>.</summary>
    public static bool IsCode(string? text) => text is not null && CodeShape().IsMatch(text);

    /// <summary>The value of a service's result, or a <see cref="JobFailedException"/> with the error's code: a job that calls a service through <see cref="Base.Service.SystemCalls"/> uses it so an error of the service is a failure of the job.</summary>
    public static T OrThrow<T>(this Base.Core.Result<T> result) => result.Ok ? result.Value : throw new JobFailedException(IsCode(result.Error!.Code) ? result.Error.Code : "job.failed");

    /// <summary>Registers a timed job (decision 625). Jobs run in the order they are registered, each in its own try, one runner for the whole app.</summary>
    public static IServiceCollection AddTimedJob(this IServiceCollection services, string name, TimeSpan every, Func<IServiceProvider, CancellationToken, Task> run)
    {
        if (name is null || !Name().IsMatch(name)) throw new ArgumentException($"A job's name is lower case letters, digits, dot, underscore and dash, at most 80 ('{name}').", nameof(name));
        if (every < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(every), "A job's interval is not negative.");
        services.AddSingleton(new TimedJob(name, every, run));
        return services;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]{0,79}\\z")]
    internal static partial Regex Name();
}

/// <summary>
/// The one runner of the timed jobs (decision 625). Every <see cref="JobOptions.Grain"/> (or when <see cref="JobWake.Wake"/> is called) it takes a lock, looks in <c>base_job_state</c> which jobs are due and runs them in the order they were registered, each in its own try, so one that
/// fails stops no other. The lock is an advisory lock of the database AND the schema, on a connection of its own: two instances never tick together, and two apps or two tests in other schemas of one database do not hold each other off. A job that fails is tried again after the back-off
/// (<see cref="JobBackoff"/>); the table keeps a code, the exception goes to the log. The health signal <see cref="FailedSignal"/> is set from the table at the end of every tick and clears with the job's next success (CONTRACT-01). The clock is the app's <see cref="TimeProvider"/>:
/// a test calls <see cref="TickAsync"/> itself and moves its clock, and removes this hosted service.
/// </summary>
public sealed class JobRunner : BackgroundService
{
    /// <summary>The named signal of <see cref="HealthState"/>: some job failed on its last try.</summary>
    public const string FailedSignal = "runner.job_failed";

    /// <summary>What the table keeps for a job that threw something that is no <see cref="JobFailedException"/>.</summary>
    public const string FailedCode = "runner.job_failed";

    private const string LockSql = "select pg_try_advisory_lock(hashtextextended('base.jobs:' || current_schema(), 0))";
    private const string UnlockSql = "select pg_advisory_unlock(hashtextextended('base.jobs:' || current_schema(), 0))";

    private readonly NpgsqlDataSource _db;
    private readonly TimedJob[] _jobs;
    private readonly IServiceProvider _services;
    private readonly JobOptions _options;
    private readonly JobWake _wake;
    private readonly TimeProvider _clock;
    private readonly HealthState _health;
    private readonly IHostApplicationLifetime? _lifetime;
    private readonly ILogger<JobRunner> _log;

    public JobRunner(NpgsqlDataSource db, IEnumerable<TimedJob> jobs, IServiceProvider services, JobOptions options, JobWake wake, TimeProvider clock, HealthState health, IHostApplicationLifetime? lifetime, ILogger<JobRunner> log)
    {
        _jobs = [.. jobs];
        var twice = _jobs.GroupBy(j => j.Name).FirstOrDefault(g => g.Count() > 1);
        if (twice is not null) throw new InvalidOperationException($"The timed job '{twice.Key}' is registered twice.");
        (_db, _services, _options, _wake, _clock, _health, _lifetime, _log) = (db, services, options, wake, clock, health, lifetime, log);
    }

    /// <summary>
    /// One tick: false when another runner of this database and schema holds the lock (nothing was run), else true after every due job was tried once. A cancelled <paramref name="ct"/> throws; a fault of a job never does.
    /// </summary>
    public async Task<bool> TickAsync(CancellationToken ct)
    {
        if (_jobs.Length == 0) return true;
        await using var conn = await _db.OpenConnectionAsync(ct);          // the lock lives on this connection and nowhere else
        await using (var take = new NpgsqlCommand(LockSql, conn))
            if (await take.ExecuteScalarAsync(ct) is not true) return false;
        try
        {
            foreach (var job in _jobs)
            {
                try { await RunIfDueAsync(job, ct); }
                catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _log.LogWarning("The state of the timed job {Job} could not be kept ({Type}).", job.Name, e.GetType().Name);          // the table was not reachable: the job is tried again at the next tick
                }
            }
            await SetHealthAsync(ct);
            return true;
        }
        finally
        {
            try { await using var give = new NpgsqlCommand(UnlockSql, conn); await give.ExecuteScalarAsync(CancellationToken.None); }
            catch { /* the connection is closed with its lock when it goes back to the pool */ }
        }
    }

    private async Task RunIfDueAsync(TimedJob job, CancellationToken ct)
    {
        var rows = await _db.QueryAsync("select next_run_at, failures from base_job_state where name = $1", static r => (Next: r.Time(0), Failures: r.GetInt32(1)), ct, job.Name);
        if (rows.Count == 1 && rows[0].Next > _clock.GetUtcNow()) return;          // a job seen for the first time has no row and is due at once
        var failures = rows.Count == 1 ? rows[0].Failures : 0;
        string? code = null;
        try
        {
            await job.Run(_services, ct);
            failures = 0;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _log.LogWarning("The timed job {Job} failed ({Failures} in a row, {Type}).", job.Name, failures + 1, e.GetType().Name);          // the type only: the exception may hold what a person entered
            failures++;
            code = e is JobFailedException f ? f.Code : FailedCode;
        }
        var now = _clock.GetUtcNow();
        var next = now + (code is null ? job.Every : JobBackoff.Delay(job.Every, _options.Grain, failures));
        await _db.ExecAsync("""
            insert into base_job_state (name, last_run_at, next_run_at, failures, error_code) values ($1, $2, $3, $4, $5)
            on conflict (name) do update set last_run_at = excluded.last_run_at, next_run_at = excluded.next_run_at, failures = excluded.failures, error_code = excluded.error_code
            """, ct, job.Name, now, next, failures, code);
    }

    private async Task SetHealthAsync(CancellationToken ct) =>
        _health.Set(FailedSignal, await _db.ScalarAsync<bool>("select exists (select 1 from base_job_state where failures > 0 and name = any($1))", ct, (object)_jobs.Select(j => j.Name).ToArray()));          // one argument that is an array, not the argument list

    /// <summary>Waits until the app has started (the migrations are done by then); with no lifetime (a test) it does not wait.</summary>
    internal static async Task WaitForStartAsync(IHostApplicationLifetime? lifetime, CancellationToken ct)
    {
        if (lifetime is null) return;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var onStart = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await using var onStop = ct.Register(() => started.TrySetCanceled(ct));
        await started.Task;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_jobs.Length == 0) return;
        try
        {
            // not before the app has started, and then one grain: the start is busy enough
            await WaitForStartAsync(_lifetime, stoppingToken);
            await _wake.SleepAsync(_options.Grain, _wake.Version, _clock, stoppingToken);
            while (true)
            {
                var seen = _wake.Version;          // a wake during the tick is kept for the sleep after it
                try { await TickAsync(stoppingToken); }
                catch (Exception e) when (e is not OperationCanceledException) { _log.LogWarning("A tick of the timed jobs failed ({Type}); the next one tries again.", e.GetType().Name); }
                await _wake.SleepAsync(_options.Grain, seen, _clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* the server stops */ }
    }
}
