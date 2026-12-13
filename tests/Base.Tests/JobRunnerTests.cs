using Base.Core;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Base.Tests;

/// <summary>
/// The timed jobs (decision 625, CONTRACT-01): the tick is driven directly with a clock the test moves, the hosted runner is never started here. A database test that is skipped is not run: use tools/check.sh or scripts/test.sh.
/// </summary>
public sealed class JobRunnerTests
{
    private static readonly JobOptions Options = new() { Grain = TimeSpan.FromMinutes(1) };

    private static JobRunner Runner(TestDb db, ManualTime clock, HealthState health, params TimedJob[] jobs) =>
        new(db.Data, jobs, new ServiceCollection().BuildServiceProvider(), Options, new JobWake(), clock, health, null, NullLogger<JobRunner>.Instance);

    private static TimedJob Job(string name, TimeSpan every, Func<Task> run) => new(name, every, (_, _) => run());

    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_back_off_is_the_longer_of_the_interval_and_the_grain_doubled_per_failure_and_at_most_a_day()
    {
        var grain = TimeSpan.FromMinutes(1);
        TimeSpan Min(double m) => TimeSpan.FromMinutes(m);
        // a job that runs often waits one grain at least: 1, 2, 4, 8 minutes
        Assert.Equal([Min(1), Min(2), Min(4), Min(8)], Enumerable.Range(1, 4).Select(n => JobBackoff.Delay(TimeSpan.Zero, grain, n)));
        Assert.Equal([Min(1), Min(2), Min(4)], Enumerable.Range(1, 3).Select(n => JobBackoff.Delay(Min(1), grain, n)));
        // a slow job: the interval is the unit (Finance: 6 h, 12 h, 24 h, 24 h)
        Assert.Equal([TimeSpan.FromHours(6), TimeSpan.FromHours(12), TimeSpan.FromHours(24), TimeSpan.FromHours(24)], Enumerable.Range(1, 4).Select(n => JobBackoff.Delay(TimeSpan.FromHours(6), grain, n)));
        Assert.Equal(Min(15), JobBackoff.Delay(Min(15), Min(1), 1));
        Assert.Equal(Min(30), JobBackoff.Delay(Min(1), Min(30), 1));          // the grain is the other unit
        // nothing below the first failure, nothing above a day, and no overflow however many failures
        Assert.Equal(Min(1), JobBackoff.Delay(TimeSpan.Zero, grain, 0));
        Assert.Equal(JobBackoff.Longest, JobBackoff.Delay(TimeSpan.Zero, grain, int.MaxValue));
        Assert.Equal(JobBackoff.Longest, JobBackoff.Delay(TimeSpan.FromDays(3), grain, 1));
    }

    [Fact]
    public async Task Jobs_run_in_the_order_they_were_registered_each_once_when_due_and_not_before_they_are_due_again()
    {
        await using var db = await TestDb.CreateAsync();
        var clock = new ManualTime(Start);
        var ran = new List<string>();
        var runner = Runner(db, clock, new HealthState(), Job("first", TimeSpan.FromMinutes(10), () => { ran.Add("first"); return Task.CompletedTask; }), Job("second", TimeSpan.Zero, () => { ran.Add("second"); return Task.CompletedTask; }));
        var ct = TestContext.Current.CancellationToken;

        Assert.True(await runner.TickAsync(ct));
        Assert.Equal(["first", "second"], ran);                                      // seen for the first time: due at once
        clock.Advance(TimeSpan.FromMinutes(1));
        await runner.TickAsync(ct);
        Assert.Equal(["first", "second", "second"], ran);                            // every = 0 is every tick; the first waits for its ten minutes
        clock.Advance(TimeSpan.FromMinutes(9));
        await runner.TickAsync(ct);
        Assert.Equal(["first", "second", "second", "first", "second"], ran);
        Assert.Equal(Start.AddMinutes(20), await db.TimeAsync("select next_run_at from base_job_state where name = 'first'"));
        Assert.Equal(Start.AddMinutes(10), await db.TimeAsync("select last_run_at from base_job_state where name = 'first'"));
    }

    [Fact]
    public async Task A_failing_job_stops_no_other_keeps_a_code_and_not_the_text_waits_with_the_back_off_and_sets_and_clears_the_signal()
    {
        await using var db = await TestDb.CreateAsync();
        var clock = new ManualTime(Start);
        var health = new HealthState();
        var broken = true;
        var ran = new List<string>();
        var runner = Runner(db, clock, health,
            Job("a", TimeSpan.Zero, () => { ran.Add("a"); return Task.CompletedTask; }),
            Job("b", TimeSpan.FromMinutes(5), () => broken ? throw new InvalidOperationException("secret detail of the failure: person@example.com") : Task.CompletedTask),
            Job("c", TimeSpan.Zero, () => { ran.Add("c"); return Task.CompletedTask; }));
        var ct = TestContext.Current.CancellationToken;

        await runner.TickAsync(ct);
        Assert.Equal(["a", "c"], ran);                                               // the failure of b stopped neither
        Assert.Contains(JobRunner.FailedSignal, health.Signals);
        Assert.True(health.Degraded);
        Assert.Equal(1, await db.ScalarAsync<int>("select failures from base_job_state where name = 'b'"));
        Assert.Equal("runner.job_failed", await db.ScalarAsync<string>("select error_code from base_job_state where name = 'b'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from base_job_state where error_code like '%secret%' or error_code like '%example.com%'"));
        // the back-off: the first failure waits max(5 min, 1 min); the second 10 minutes, the third 20
        Assert.Equal(Start.AddMinutes(5), await db.TimeAsync("select next_run_at from base_job_state where name = 'b'"));
        clock.Advance(TimeSpan.FromMinutes(5));
        await runner.TickAsync(ct);
        Assert.Equal(Start.AddMinutes(5 + 10), await db.TimeAsync("select next_run_at from base_job_state where name = 'b'"));
        Assert.Equal(2, await db.ScalarAsync<int>("select failures from base_job_state where name = 'b'"));
        clock.Advance(TimeSpan.FromMinutes(10));
        await runner.TickAsync(ct);
        Assert.Equal(Start.AddMinutes(5 + 10 + 20), await db.TimeAsync("select next_run_at from base_job_state where name = 'b'"));

        // the next success clears the count, the code and the signal
        broken = false;
        clock.Advance(TimeSpan.FromMinutes(20));
        await runner.TickAsync(ct);
        Assert.Equal(0, await db.ScalarAsync<int>("select failures from base_job_state where name = 'b'"));
        Assert.Null(await db.ScalarAsync<string?>("select error_code from base_job_state where name = 'b'"));
        Assert.False(health.Degraded);
    }

    [Fact]
    public async Task A_job_that_names_its_own_code_keeps_that_code_and_an_error_of_a_service_is_a_failure_of_the_job()
    {
        await using var db = await TestDb.CreateAsync();
        var runner = Runner(db, new ManualTime(Start), new HealthState(), Job("coded", TimeSpan.Zero, () => throw new JobFailedException("bank.unreachable")),
            Job("service", TimeSpan.Zero, () => { Result<int> failed = Error.Conflict("sync.running", "A sync is running with Some Name."); failed.OrThrow(); return Task.CompletedTask; }));
        await runner.TickAsync(TestContext.Current.CancellationToken);
        Assert.Equal("bank.unreachable", await db.ScalarAsync<string>("select error_code from base_job_state where name = 'coded'"));
        Assert.Equal("sync.running", await db.ScalarAsync<string>("select error_code from base_job_state where name = 'service'"));
        Assert.False(JobExtensions.IsCode("A sentence with spaces"));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddTimedJob("Bad Name", TimeSpan.Zero, (_, _) => Task.CompletedTask));
        Assert.Throws<InvalidOperationException>(() => Runner(db, new ManualTime(Start), new HealthState(), Job("same", TimeSpan.Zero, () => Task.CompletedTask), Job("same", TimeSpan.Zero, () => Task.CompletedTask)));
    }

    [Fact]
    public async Task Two_runners_on_one_schema_never_tick_at_once_and_two_schemas_do_not_hold_each_other_off()
    {
        await using var db = await TestDb.CreateAsync();
        await using var other = await TestDb.CreateAsync();          // another schema of the same database
        var ct = TestContext.Current.CancellationToken;
        var inside = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var ranB = false;
        var first = Runner(db, new ManualTime(Start), new HealthState(), Job("slow", TimeSpan.Zero, async () => { inside.SetResult(); await release.Task; }));
        var second = Runner(db, new ManualTime(Start), new HealthState(), Job("b", TimeSpan.Zero, () => { ranB = true; return Task.CompletedTask; }));
        var elsewhere = Runner(other, new ManualTime(Start), new HealthState(), Job("slow", TimeSpan.Zero, () => Task.CompletedTask));

        var running = first.TickAsync(ct);
        await inside.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        Assert.False(await second.TickAsync(ct));                                    // the same schema: skipped, not waited for
        Assert.False(ranB);
        Assert.True(await elsewhere.TickAsync(ct));                                  // another schema: not held off
        release.SetResult();
        Assert.True(await running.WaitAsync(TimeSpan.FromSeconds(20), ct));
        Assert.True(await second.TickAsync(ct));                                     // the lock was given back
        Assert.True(ranB);
    }

    [Fact]
    public async Task A_wake_ends_the_sleep_early_is_kept_while_the_runner_is_busy_and_a_sleep_ends_by_itself()
    {
        var wake = new JobWake();
        var ct = TestContext.Current.CancellationToken;
        var seen = wake.Version;
        var sleep = wake.SleepAsync(TimeSpan.FromMinutes(5), seen, TimeProvider.System, ct);
        Assert.False(sleep.IsCompleted);
        wake.Wake();
        Assert.True(await sleep.WaitAsync(TimeSpan.FromSeconds(10), ct));            // woken long before the five minutes
        // a wake during the work: the next sleep after it ends at once
        seen = wake.Version;
        wake.Wake();
        Assert.True(await wake.SleepAsync(TimeSpan.FromMinutes(5), seen, TimeProvider.System, ct).WaitAsync(TimeSpan.FromSeconds(10), ct));
        // no wake: the time is up
        Assert.False(await wake.SleepAsync(TimeSpan.FromMilliseconds(30), wake.Version, TimeProvider.System, ct));
    }
}
