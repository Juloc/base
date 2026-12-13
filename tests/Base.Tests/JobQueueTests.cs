using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Base.Tests;

/// <summary>
/// The leased job queue (decision 626): one live job per key, a take with <c>for update skip locked</c>, an expired lease counts as an attempt, every write fenced by the lease, the back-off, the sweep. The workers are driven directly with a clock the test moves.
/// A database test that is skipped is not run: use tools/check.sh or scripts/test.sh.
/// </summary>
public sealed class JobQueueTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>The handler of the tests: what it does is set by each test.</summary>
    public sealed class Probe : IJobHandler
    {
        public Func<JobRun, CancellationToken, Task> Do { get; set; } = (_, _) => Task.CompletedTask;
        public List<(int Attempt, string Key)> Seen { get; } = [];

        public Task HandleAsync(JobRun job, CancellationToken ct)
        {
            Seen.Add((job.Attempt, job.Key));
            return Do(job, ct);
        }
    }

    private sealed class WhoAmI : Service<None, string>
    {
        public override ServiceInfo Info => new(Op.Read, "jt.read");
        protected override ValueTask<Result<string>> Run(Call<None> c) => ValueTask.FromResult<Result<string>>(c.Caller.Role + "/" + c.Caller.Via);
    }

    private sealed class SysPing : Service<None, string>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Read);
        protected override ValueTask<Result<string>> Run(Call<None> c) => ValueTask.FromResult<Result<string>>("system");
    }

    private sealed class SysInsert : Service<string, int>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Write);
        protected override async ValueTask<Result<int>> Run(Call<string> c) => await c.Tx.ExecAsync("insert into jt_fence (n) values ($1)", c.Ct, c.In);
    }

    private sealed class Logs : ILogger<JobWorkers>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + (exception is null ? "" : " | " + exception));
    }

    private sealed class Kit : IAsyncDisposable
    {
        public required TestDb Db { get; init; }
        public required TestAccounts Accounts { get; init; }
        public required ManualTime Clock { get; init; }
        public required JobQueue Queue { get; init; }
        public required JobWorkers Workers { get; init; }
        public required Probe Probe { get; init; }
        public required Logs Log { get; init; }
        public required SessionAccess Access { get; init; }
        public required SystemCalls Calls { get; init; }

        public async Task<Guid> EnqueueAsync(string key, object? payload = null, DateTimeOffset? runAt = null, Guid? person = null, string kind = "probe")
        {
            await using var tx = await SqlTx.BeginAsync(Db.Data, TestContext.Current.CancellationToken);
            var id = await Queue.EnqueueAsync(tx, kind, key, payload, runAt, person, TestContext.Current.CancellationToken);
            await tx.CommitAsync(TestContext.Current.CancellationToken);
            return id;
        }

        public Task<string> StateAsync(Guid id) => Db.ScalarAsync<string>("select state from base_jobs where id = $1", id);
        public Task<int> AttemptsAsync(Guid id) => Db.ScalarAsync<int>("select attempts from base_jobs where id = $1", id);

        public async Task<Guid> PersonAsync(string name, string role) =>
            (await Accounts.Users.CreateAsync(name, "!no-password-matches-this", "made-up-secret", confirmed: true, [], [role], replacePending: false, TestContext.Current.CancellationToken)).Id;

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private static async Task<Kit> StartAsync(JobOptions? options = null, TimeProvider? clock = null, int maxAttempts = 3)
    {
        var db = await TestDb.CreateAsync();
        var accounts = new TestAccounts(db);
        var manual = new ManualTime(Start);
        var time = clock ?? manual;
        var o = options ?? new JobOptions();
        var access = new SessionAccess(accounts.Sessions, accounts.Audit);
        var calls = new SystemCalls(new DataSources(db.Data, db.Data), access, access, new Permissions(new Dictionary<string, string[]> { ["member"] = ["jt.read"] }), time, null, access);
        var probe = new Probe();
        var services = new ServiceCollection().AddSingleton(probe).BuildServiceProvider();
        var regs = new[] { new JobHandlerRegistration("probe", maxAttempts, 1, typeof(Probe)) };
        var queue = new JobQueue(db.Data, regs, o, time);
        var log = new Logs();
        return new Kit { Db = db, Accounts = accounts, Clock = manual, Queue = queue, Workers = new JobWorkers(queue, regs, services, calls, o, new JobWake(), time, null, log), Probe = probe, Log = log, Access = access, Calls = calls };
    }

    [Fact]
    public async Task One_live_job_per_kind_and_key_a_second_call_returns_the_live_id_and_a_finished_key_is_free_again()
    {
        await using var kit = await StartAsync();
        var first = await kit.EnqueueAsync("receipt-1");
        Assert.Equal(first, await kit.EnqueueAsync("receipt-1"));
        Assert.NotEqual(first, await kit.EnqueueAsync("receipt-2"));
        Assert.Equal(2L, await kit.Db.ScalarAsync<long>("select count(*) from base_jobs"));

        Assert.True(await kit.Workers.RunOneAsync("probe", TestContext.Current.CancellationToken));          // receipt-1 runs, and ends
        Assert.Equal("done", await kit.StateAsync(first));
        var again = await kit.EnqueueAsync("receipt-1");
        Assert.NotEqual(first, again);
        Assert.Equal("queued", await kit.StateAsync(again));

        // a job made in a write that rolls back does not exist; an unknown kind and a too long key are refused before anything is written
        await using (var tx = await SqlTx.BeginAsync(kit.Db.Data, TestContext.Current.CancellationToken))
        {
            await kit.Queue.EnqueueAsync(tx, "probe", "rolled-back", ct: TestContext.Current.CancellationToken);
            await tx.RollbackAsync();
            await Assert.ThrowsAsync<ArgumentException>(() => kit.Queue.EnqueueAsync(tx, "nobody", "x", ct: TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<ArgumentException>(() => kit.Queue.EnqueueAsync(tx, "probe", new string('k', 201), ct: TestContext.Current.CancellationToken));
        }
        Assert.Equal(0L, await kit.Db.ScalarAsync<long>("select count(*) from base_jobs where key = 'rolled-back'"));
    }

    [Fact]
    public async Task A_job_that_is_due_runs_with_its_payload_and_is_done_and_one_that_is_not_due_waits_for_its_time()
    {
        await using var kit = await StartAsync();
        var ct = TestContext.Current.CancellationToken;
        string? seen = null;
        kit.Probe.Do = (job, _) => { seen = job.Payload<Dictionary<string, string>>()!["name"]; return Task.CompletedTask; };
        var later = await kit.EnqueueAsync("later", new { name = "b" }, runAt: Start.AddMinutes(10));
        Assert.False(await kit.Workers.RunOneAsync("probe", ct));                    // nothing is due
        var now = await kit.EnqueueAsync("now", new { name = "a" });
        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal("a", seen);
        Assert.Equal("done", await kit.StateAsync(now));
        Assert.Equal(1, await kit.AttemptsAsync(now));
        Assert.Equal("queued", await kit.StateAsync(later));
        kit.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal("b", seen);
        Assert.Equal("done", await kit.StateAsync(later));
        Assert.Null(await kit.Db.ScalarAsync<string?>("select error_code from base_jobs where id = $1", later));
    }

    [Fact]
    public async Task A_fault_is_one_more_attempt_after_the_back_off_and_the_last_one_is_failed_with_a_code_and_nothing_of_the_job_is_logged()
    {
        await using var kit = await StartAsync(maxAttempts: 3);
        var ct = TestContext.Current.CancellationToken;
        kit.Probe.Do = (_, _) => throw new InvalidOperationException("secret text of the failure for person@example.com");
        var id = await kit.EnqueueAsync("receipt-9", new { shop = "Private Shop Name" });

        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal("queued", await kit.StateAsync(id));
        Assert.Equal(Start.AddMinutes(1), await kit.Db.TimeAsync("select run_at from base_jobs where id = $1", id));          // the first failure: one minute
        Assert.False(await kit.Workers.RunOneAsync("probe", ct));                    // not due yet
        kit.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal(Start.AddMinutes(1 + 2), await kit.Db.TimeAsync("select run_at from base_jobs where id = $1", id));          // the second: two
        kit.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal("failed", await kit.StateAsync(id));                           // the third try was the last
        Assert.Equal(3, await kit.AttemptsAsync(id));
        Assert.Equal("job.failed", await kit.Db.ScalarAsync<string>("select error_code from base_jobs where id = $1", id));
        kit.Clock.Advance(TimeSpan.FromDays(2));
        Assert.False(await kit.Workers.RunOneAsync("probe", ct));                    // a failed job is never taken again
        Assert.Equal([(1, "receipt-9"), (2, "receipt-9"), (3, "receipt-9")], kit.Probe.Seen);

        Assert.NotEmpty(kit.Log.Lines);
        Assert.All(kit.Log.Lines, l => { Assert.DoesNotContain("secret", l); Assert.DoesNotContain("example.com", l); Assert.DoesNotContain("Private Shop", l); Assert.DoesNotContain("receipt-9", l); });
    }

    [Fact]
    public async Task A_handler_may_name_its_own_code_and_a_service_error_becomes_the_code_of_the_failed_job()
    {
        await using var kit = await StartAsync(maxAttempts: 1);
        var ct = TestContext.Current.CancellationToken;
        kit.Probe.Do = (_, _) => throw new JobFailedException("read.unreadable");
        var id = await kit.EnqueueAsync("a");
        await kit.Workers.RunOneAsync("probe", ct);
        Assert.Equal("failed", await kit.StateAsync(id));
        Assert.Equal("read.unreadable", await kit.Db.ScalarAsync<string>("select error_code from base_jobs where id = $1", id));
    }

    [Fact]
    public async Task An_expired_lease_is_taken_again_and_counts_an_attempt_and_one_on_its_last_attempt_is_failed_not_run()
    {
        await using var kit = await StartAsync(maxAttempts: 2);
        var ct = TestContext.Current.CancellationToken;
        var id = await kit.EnqueueAsync("receipt-1");
        var dead = await kit.Queue.TakeAsync("probe", ct);                           // a worker took it and died: nothing finishes it
        Assert.NotNull(dead);
        Assert.Equal("running", await kit.StateAsync(id));
        Assert.False(await kit.Workers.RunOneAsync("probe", ct));                    // its lease is still good: nobody takes it
        kit.Clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));     // the lease ran out
        Assert.True(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal([(2, "receipt-1")], kit.Probe.Seen);                            // the dead worker's try was the first
        Assert.Equal(2, await kit.AttemptsAsync(id));
        Assert.Equal("done", await kit.StateAsync(id));

        // a second job whose worker died on its LAST attempt is failed with its own code and the handler is not run
        kit.Probe.Seen.Clear();
        var other = await kit.EnqueueAsync("receipt-2");
        await kit.Queue.TakeAsync("probe", ct);
        kit.Clock.Advance(TimeSpan.FromMinutes(6));
        await kit.Queue.TakeAsync("probe", ct);                                      // the second attempt, died too
        kit.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.False(await kit.Workers.RunOneAsync("probe", ct));
        Assert.Equal("failed", await kit.StateAsync(other));
        Assert.Equal("job.lease_lost", await kit.Db.ScalarAsync<string>("select error_code from base_jobs where id = $1", other));
        Assert.Empty(kit.Probe.Seen);
    }

    [Fact]
    public async Task The_lease_of_a_worker_that_was_replaced_cannot_write_and_cannot_finish_the_job_and_the_new_one_can()
    {
        await using var kit = await StartAsync();
        var ct = TestContext.Current.CancellationToken;
        var id = await kit.EnqueueAsync("receipt-1");
        var old = (await kit.Queue.TakeAsync("probe", ct))!;
        var oldLease = new JobLease(old.Id, old.Lease);
        await using (var tx = await SqlTx.BeginAsync(kit.Db.Data, ct))
        {
            await oldLease.FenceAsync(tx, ct);                                       // current: no throw
            await tx.RollbackAsync();
        }
        kit.Clock.Advance(TimeSpan.FromMinutes(6));
        var fresh = (await kit.Queue.TakeAsync("probe", ct))!;
        Assert.NotEqual(old.Lease, fresh.Lease);

        await using (var tx = await SqlTx.BeginAsync(kit.Db.Data, ct))
        {
            await Assert.ThrowsAsync<JobLeaseLostException>(async () => await oldLease.FenceAsync(tx, ct));
            await tx.RollbackAsync();
        }
        await using (var tx = await SqlTx.BeginAsync(kit.Db.Data, ct))
        {
            await new JobLease(fresh.Id, fresh.Lease).FenceAsync(tx, ct);
            await tx.RollbackAsync();
        }
        Assert.False(await kit.Queue.DoneAsync(old, ct));                            // the stale worker cannot finish it, fail it or extend it
        Assert.False(await kit.Queue.FailedAsync(old, "job.failed", ct));
        Assert.False(await kit.Queue.RenewAsync(old, ct));
        Assert.Equal("running", await kit.StateAsync(id));
        Assert.True(await kit.Queue.DoneAsync(fresh, ct));
        Assert.Equal("done", await kit.StateAsync(id));
        // and a job that is gone has no lease at all
        await using (var tx = await SqlTx.BeginAsync(kit.Db.Data, ct))
        {
            await Assert.ThrowsAsync<JobLeaseLostException>(async () => await new JobLease(Guid.NewGuid(), fresh.Lease).FenceAsync(tx, ct));
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task A_job_that_another_worker_holds_is_skipped_not_waited_for_and_two_takes_at_once_never_get_the_same_job()
    {
        await using var kit = await StartAsync();
        var ct = TestContext.Current.CancellationToken;
        var a = await kit.EnqueueAsync("a");
        // a row locked by another transaction is skipped
        await using (var holder = await SqlTx.BeginAsync(kit.Db.Data, ct))
        {
            await holder.QueryAsync("select 1 from base_jobs where id = $1 for update", static r => r.GetInt32(0), ct, a);
            Assert.Null(await kit.Queue.TakeAsync("probe", ct).WaitAsync(TimeSpan.FromSeconds(20), ct));
            await holder.RollbackAsync();
        }
        var b = await kit.EnqueueAsync("b");
        var takes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => kit.Queue.TakeAsync("probe", ct)));
        var got = takes.Where(t => t is not null).Select(t => t!.Id).ToList();
        Assert.Equal(2, got.Count);
        Assert.Equal(got.Count, got.Distinct().Count());
        Assert.Equal(new[] { a, b }.Order(), got.Order());
    }

    [Fact]
    public async Task A_job_with_a_person_runs_its_services_as_that_person_and_one_without_as_the_system_and_a_person_who_is_gone_fails_the_job()
    {
        await using var kit = await StartAsync(maxAttempts: 1);
        var ct = TestContext.Current.CancellationToken;
        var results = new List<string>();
        kit.Probe.Do = async (job, token) => results.Add((await job.CallAsync<None, string>(job.PersonId is null ? new SysPing() : new WhoAmI(), default, token)).OrThrow());
        var mia = await kit.PersonAsync("mia", "member");
        await kit.EnqueueAsync("as-person", person: mia);
        await kit.EnqueueAsync("as-system");
        await kit.Workers.RunOneAsync("probe", ct);
        await kit.Workers.RunOneAsync("probe", ct);
        Assert.Equal(["member/Job", "system"], results.Order(StringComparer.Ordinal).ToArray());

        var bo = await kit.PersonAsync("bo", "member");
        var id = await kit.EnqueueAsync("gone", person: bo);
        await kit.Db.ExecAsync("update users set state = 'blocked' where id = $1", bo);
        await kit.Workers.RunOneAsync("probe", ct);
        Assert.Equal("failed", await kit.StateAsync(id));
        Assert.Equal("job.person_gone", await kit.Db.ScalarAsync<string>("select error_code from base_jobs where id = $1", id));
        // the job goes with its person
        var third = await kit.PersonAsync("cy", "member");
        await kit.EnqueueAsync("cy-job", person: third);
        await kit.Db.ExecAsync("delete from users where id = $1", third);
        Assert.Equal(0L, await kit.Db.ScalarAsync<long>("select count(*) from base_jobs where key = 'cy-job'"));
    }

    [Fact]
    public async Task While_a_handler_runs_its_lease_is_renewed_so_nobody_takes_the_job_and_a_lease_that_was_taken_away_stops_the_handler_and_leaves_the_job_alone()
    {
        await using var kit = await StartAsync(new JobOptions { Lease = TimeSpan.FromSeconds(3), QueuePoll = TimeSpan.FromMilliseconds(50) }, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        // renewed: the handler runs for longer than a lease, and a second worker finds nothing to take meanwhile
        var started = new TaskCompletionSource();
        kit.Probe.Do = async (_, token) => { started.SetResult(); await Task.Delay(TimeSpan.FromMilliseconds(4500), token); };
        var id = await kit.EnqueueAsync("long");
        var run = kit.Workers.RunOneAsync("probe", ct);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        await Task.Delay(3600, ct);          // more than a whole lease: only the renewals keep the job
        Assert.Null(await kit.Queue.TakeAsync("probe", ct));
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(20), ct));
        Assert.Equal("done", await kit.StateAsync(id));
        Assert.Equal(1, await kit.AttemptsAsync(id));

        // taken away: another lease is written under the handler; the renewal sees it, cancels the handler, and the worker touches nothing
        var stolen = new TaskCompletionSource();
        var cancelled = false;
        kit.Probe.Do = async (_, token) =>
        {
            stolen.SetResult();
            try { await Task.Delay(TimeSpan.FromSeconds(30), token); }
            catch (OperationCanceledException) { cancelled = true; throw; }
        };
        var id2 = await kit.EnqueueAsync("stolen");
        var run2 = kit.Workers.RunOneAsync("probe", ct);
        await stolen.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        var thief = Guid.NewGuid();
        await kit.Db.ExecAsync("update base_jobs set lease = $2 where id = $1", id2, thief);
        Assert.True(await run2.WaitAsync(TimeSpan.FromSeconds(20), ct));
        Assert.True(cancelled);
        Assert.Equal("running", await kit.StateAsync(id2));
        Assert.Equal(thief, await kit.Db.ScalarAsync<Guid>("select lease from base_jobs where id = $1", id2));
    }

    [Fact]
    public async Task A_service_write_of_a_worker_whose_lease_was_taken_away_is_refused_and_rolled_back_and_one_of_the_current_worker_is_not()
    {
        await using var kit = await StartAsync();
        var ct = TestContext.Current.CancellationToken;
        await kit.Db.ExecAsync("create table jt_fence (n text)");
        await kit.EnqueueAsync("receipt-1");
        var old = (await kit.Queue.TakeAsync("probe", ct))!;
        kit.Clock.Advance(TimeSpan.FromMinutes(6));
        var fresh = (await kit.Queue.TakeAsync("probe", ct))!;
        JobRun RunOf(TakenJob t) => new(t.Id, "probe", t.Key, null, t.Payload, t.Attempt, t.MaxAttempts, new JobLease(t.Id, t.Lease), kit.Calls);

        await Assert.ThrowsAsync<JobLeaseLostException>(async () => await RunOf(old).CallAsync<string, int>(new SysInsert(), "stale", ct));
        Assert.Equal(0L, await kit.Db.ScalarAsync<long>("select count(*) from jt_fence"));
        Assert.True((await RunOf(fresh).CallAsync<string, int>(new SysInsert(), "current", ct)).Ok);
        Assert.Equal(["current"], await kit.Db.ScalarAsync<string[]>("select array_agg(n) from jt_fence"));
    }

    [Fact]
    public async Task The_sweep_removes_done_jobs_after_a_week_and_nothing_else()
    {
        await using var kit = await StartAsync();
        var ct = TestContext.Current.CancellationToken;
        var old = await kit.EnqueueAsync("old");
        await kit.Workers.RunOneAsync("probe", ct);                                  // done at Start
        kit.Clock.Advance(TimeSpan.FromDays(5));
        var recent = await kit.EnqueueAsync("recent");
        await kit.Workers.RunOneAsync("probe", ct);                                  // done five days later
        await kit.EnqueueAsync("waiting", runAt: Start.AddDays(30));
        kit.Probe.Do = (_, _) => throw new InvalidOperationException();
        var broken = await kit.EnqueueAsync("broken");
        await kit.Db.ExecAsync("update base_jobs set max_attempts = 1 where id = $1", broken);
        await kit.Workers.RunOneAsync("probe", ct);
        Assert.Equal("failed", await kit.StateAsync(broken));

        Assert.Equal(0, await kit.Queue.SweepAsync(ct));                             // five days: nothing is old enough
        kit.Clock.Advance(TimeSpan.FromDays(3));                                     // 8 days after the first, 3 after the second
        Assert.Equal(1, await kit.Queue.SweepAsync(ct));
        Assert.Equal(0L, await kit.Db.ScalarAsync<long>("select count(*) from base_jobs where id = $1", old));
        kit.Clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal(1, await kit.Queue.SweepAsync(ct));
        Assert.Equal(0L, await kit.Db.ScalarAsync<long>("select count(*) from base_jobs where id = $1", recent));
        Assert.Equal(["failed", "queued"], (await kit.Db.ScalarAsync<string[]>("select array_agg(state order by state) from base_jobs")));
    }

    [Fact]
    public void The_registration_checks_its_numbers_and_names_and_a_kind_has_one_handler()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => services.AddJobHandler<Probe>("Bad Kind", 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddJobHandler<Probe>("probe", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddJobHandler<Probe>("probe", 3, parallel: 17));
        services.AddJobHandler<Probe>("probe", 3, 2);
        services.AddJobHandler<Probe>("probe", 3);
        var regs = services.BuildServiceProvider().GetServices<JobHandlerRegistration>();
        Assert.Throws<InvalidOperationException>(() => new JobQueue(null!, regs, new JobOptions(), TimeProvider.System));
    }
}
