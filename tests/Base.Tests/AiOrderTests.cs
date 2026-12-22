using Base.Core;
using Base.Data;
using Base.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using World = Base.Tests.HubAiTests.World;

namespace Base.Tests;

/// <summary>
/// Large AI jobs (AI-01): an order is off until an admin allows it, a person has one, its calls count against it and never past its number (also at the same moment and after a restart), and nothing goes to the hub
/// for an order that is over or put off. Against the gateway of the tests and a throwaway database, as <see cref="HubAiTests"/>.
/// </summary>
public sealed class AiOrderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Handler(Func<JobContext, CancellationToken, Task> run) : IJobHandler
    {
        public string Kind => "big";
        public Task RunAsync(JobContext job, CancellationToken ct) => run(job, ct);
    }

    private static async Task<World> CreateAsync(int largest = 10)
    {
        var w = await World.CreateAsync();
        if (largest > 0) await w.SetInstanceAsync("ai.order_calls", largest);
        return w;
    }

    private static AiOrders Orders(World w) => w.Get<AiOrders>();

    private static async Task<Result<Guid>> StartAsync(World w, int calls, Guid? user = null)
    {
        await using var tx = await SqlTx.BeginAsync(w.Db.Data, Ct);
        var order = await Orders(w).StartAsync(tx, user ?? w.AdminId, "test.big", calls, Ct);
        await tx.CommitAsync(Ct);
        return order;
    }

    private static Task<Result<string>> AskAsync(World w, Guid order) => w.Ai.InOrder(order).AskAsync("test.ask", "system", "text", ct: Ct);

    private static Task<int> UsedAsync(World w, Guid order) => w.Db.ScalarAsync<int>("select used from ai_orders where id = $1", order);

    private static async Task<AiOrder?> ReadAsync(World w, Guid order, Guid user)
    {
        await using var read = new SqlScope(w.Db.Data);
        return await Orders(w).ReadAsync(read, order, user, Ct);
    }

    private static JobWorker Worker(World w, IJobHandler handler) => new(w.Db.Data, [handler], w.Clock, NullLogger<JobWorker>.Instance);

    private static async Task QueueAsync(World w, SqlTx tx) => await new Jobs(true, w.Clock).QueueAsync(tx, "big", "1", ct: Ct);

    [Fact]
    public async Task An_order_is_off_until_an_admin_allows_one_and_no_larger_than_allowed()
    {
        await using var w = await CreateAsync(largest: 0);
        Assert.Equal(AiCodes.OrdersOff, (await StartAsync(w, 1)).Error!.Code);
        Assert.False((await w.SaveAsync("ai.order_calls", "5001", instance: true)).Ok);
        await w.SetInstanceAsync("ai.order_calls", 10);
        var tooLarge = (await StartAsync(w, 11)).Error!;
        Assert.Equal((AiCodes.OrderTooLarge, "10"), (tooLarge.Code, tooLarge.Fields!["max"]));
        await w.SetAsync("ai.enabled", false);
        Assert.Equal(AiCodes.Off, (await StartAsync(w, 10)).Error!.Code);
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from ai_orders"));
    }

    [Fact]
    public async Task A_person_has_one_running_order_also_for_two_starts_at_once_and_an_expired_one_counts_as_over()
    {
        await using var w = await CreateAsync();
        var both = await Task.WhenAll(StartAsync(w, 2), StartAsync(w, 2));
        Assert.Single(both, r => r.Ok);
        Assert.Equal(AiCodes.OrderRunning, both.Single(r => !r.Ok).Error!.Code);
        var first = both.Single(r => r.Ok).Value;
        Assert.True((await StartAsync(w, 2, await w.PersonAsync("ben"))).Ok);                  // one per person, not per app

        w.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(AiOrderState.Expired, (await ReadAsync(w, first, w.AdminId))!.State);
        Assert.True((await StartAsync(w, 2)).Ok);

        // a month after its end the row is gone
        var purge = Worker(w, new Handler((_, _) => Task.CompletedTask));
        w.Clock.Advance(TimeSpan.FromDays(31));
        await purge.PurgeAsync(Ct);
        Assert.Null(await ReadAsync(w, first, w.AdminId));
    }

    [Fact]
    public async Task Calls_at_the_same_moment_never_pass_the_number_of_the_order()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AskAsync(w, order)));
        Assert.Equal(3, results.Count(r => r.Ok));
        Assert.All(results.Where(r => !r.Ok), r => Assert.Equal(AiCodes.OrderSpent, r.Error!.Code));
        Assert.Equal(3, w.Hub.Chats.Count);
        Assert.Equal(3, await UsedAsync(w, order));
    }

    [Fact]
    public async Task Calls_of_an_order_and_calls_of_the_day_are_counted_apart()
    {
        await using var w = await CreateAsync();
        await w.SetAsync("ai.daily_calls", 1);
        await w.SetInstanceAsync("ai.daily_calls_cap", 1);
        var order = (await StartAsync(w, 3)).Value;
        Assert.True((await AskAsync(w, order)).Ok);
        Assert.Equal(0L, await w.CountedAsync());
        Assert.True((await w.AskAsync()).Ok);                                                    // the day's one call is still free
        Assert.Equal(AiCodes.Limit, (await w.AskAsync()).Error!.Code);
        Assert.Equal(1, await UsedAsync(w, order));
        Assert.True((await AskAsync(w, order)).Ok);                                              // and the order goes on past the day's limit
        var picture = await w.Ai.InOrder(order).DrawAsync("test.draw", "a fox", ct: Ct);
        Assert.True(picture.Ok, picture.Error?.Code);
        Assert.Equal((3, 1L), (await UsedAsync(w, order), await w.CountedAsync()));
        // the person's switch holds as in a normal call, and nothing is taken
        var other = (await StartAsync(w, 3, await w.PersonAsync("ben"))).Value;
        await w.Db.ExecAsync("delete from user_settings where key = 'ai.enabled'");
        Assert.Equal(AiCodes.Off, (await AskAsync(w, other)).Error!.Code);
        Assert.Equal(0, await UsedAsync(w, other));
    }

    [Fact]
    public async Task Only_its_person_reads_and_stops_an_order_and_one_that_is_over_sends_nothing()
    {
        await using var w = await CreateAsync();
        var ben = await w.PersonAsync("ben");
        var order = (await StartAsync(w, 3)).Value;
        Assert.Null(await ReadAsync(w, order, ben));
        Assert.False(await Orders(w).StopAsync(order, ben, Ct));
        var mine = (await ReadAsync(w, order, w.AdminId))!;
        Assert.Equal((AiOrderState.Running, 3, 0), (mine.State, mine.Calls, mine.Used));

        Assert.True(await Orders(w).StopAsync(order, w.AdminId, Ct));
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, order)).Error!.Code);
        Assert.Equal(AiOrderState.Stopped, (await ReadAsync(w, order, w.AdminId))!.State);

        var done = (await StartAsync(w, 3)).Value;
        Assert.True(await Orders(w).FinishAsync(done, Ct));
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, done)).Error!.Code);

        var old = (await StartAsync(w, 3)).Value;
        w.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, old)).Error!.Code);
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, Guid.NewGuid())).Error!.Code);
        Assert.Empty(w.Hub.Chats);
    }

    [Fact]
    public async Task An_admin_who_switches_large_jobs_off_or_a_blocked_person_stops_the_order_at_its_next_call()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        await w.SetInstanceAsync("ai.order_calls", 1);                                          // smaller than the order: it goes on
        Assert.True((await AskAsync(w, order)).Ok);
        await w.SetInstanceAsync("ai.order_calls", 0);
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, order)).Error!.Code);
        Assert.Equal(AiOrderState.Stopped, (await ReadAsync(w, order, w.AdminId))!.State);

        await w.SetInstanceAsync("ai.order_calls", 10);
        var ben = await w.PersonAsync("ben");
        var his = (await StartAsync(w, 3, ben)).Value;
        await w.Db.ExecAsync("update users set state = 'blocked' where name = 'ben'");
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, his)).Error!.Code);
        Assert.Equal(AiOrderState.Stopped, (await ReadAsync(w, his, ben))!.State);
        Assert.Single(w.Hub.Chats);
    }

    [Fact]
    public async Task A_stop_while_a_call_is_in_flight_lets_it_finish_and_refuses_the_next()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Hub.Answer = async _ => { reached.TrySetResult(); await release.Task; return Results.Json(new { text = "late" }); };
        var call = AskAsync(w, order);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.True(await Orders(w).StopAsync(order, w.AdminId, Ct));
        release.SetResult();
        Assert.Equal("late", (await call).Value);
        w.Hub.Answer = null;
        Assert.Equal(AiCodes.OrderStopped, (await AskAsync(w, order)).Error!.Code);
        Assert.Equal(1, await UsedAsync(w, order));
        Assert.Single(w.Hub.Chats);
    }

    [Fact]
    public async Task A_used_up_budget_gives_the_call_back_and_puts_the_job_off_until_the_time_of_the_hub()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        var resets = w.Clock.GetUtcNow().AddHours(5);
        resets = new DateTimeOffset(resets.Year, resets.Month, resets.Day, resets.Hour, resets.Minute, resets.Second, TimeSpan.Zero);
        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(429, "budget_exceeded", resets.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")));

        await using (var tx = await SqlTx.BeginAsync(w.Db.Data, Ct)) { await QueueAsync(w, tx); await tx.CommitAsync(Ct); }
        var answers = new List<string>();
        var worker = Worker(w, new Handler(async (_, ct) => answers.Add((await w.Ai.InOrder(order).AskAsync("test.ask", "system", "text", ct: ct)).Value)));
        Assert.True(await worker.RunOnceAsync(Ct));
        Assert.Equal(("waiting", 0), (await w.Db.ScalarAsync<string>("select state from jobs"), await w.Db.ScalarAsync<int>("select tries from jobs")));
        Assert.Equal(resets.UtcDateTime, await w.Db.ScalarAsync<DateTime>("select run_after from jobs"));
        Assert.Equal(0, await UsedAsync(w, order));
        Assert.Equal(resets, (await ReadAsync(w, order, w.AdminId))!.ResumeAt);

        // until then every further call puts itself off without asking the hub
        Assert.Equal(resets, (await Assert.ThrowsAsync<JobLaterException>(() => AskAsync(w, order))).Until);
        Assert.Single(w.Hub.Chats);
        Assert.Equal(0, await UsedAsync(w, order));

        w.Hub.Answer = null;
        w.Clock.Advance(TimeSpan.FromHours(5));
        Assert.True(await worker.RunOnceAsync(Ct));
        Assert.Equal(w.Hub.Text, Assert.Single(answers));
        Assert.Equal(1, await UsedAsync(w, order));

        // a budget without a time waits an hour
        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(429, "rate_limited"));
        Assert.Equal(w.Clock.GetUtcNow().AddHours(1), (await Assert.ThrowsAsync<JobLaterException>(() => AskAsync(w, order))).Until);
        Assert.Equal(1, await UsedAsync(w, order));
    }

    [Fact]
    public async Task A_call_the_hub_may_have_taken_counts_and_one_it_refused_is_given_back_and_put_off()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(503, "provider_error"));
        Assert.Equal(AiCodes.Unavailable, (await AskAsync(w, order)).Error!.Code);
        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(400, "bad_request"));
        Assert.Equal(AiCodes.Failed, (await AskAsync(w, order)).Error!.Code);
        Assert.Equal(2, await UsedAsync(w, order));

        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(503, "provider_off"));
        Assert.Equal(w.Clock.GetUtcNow().AddMinutes(10), (await Assert.ThrowsAsync<JobLaterException>(() => AskAsync(w, order))).Until);
        Assert.Equal(2, await UsedAsync(w, order));
    }

    [Fact]
    public async Task A_missing_right_is_told_to_the_app_and_does_not_make_the_order_wait()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        w.Hub.Answer = _ => Task.FromResult(TestAiHub.Error(403, "files_not_allowed"));
        Assert.Equal(AiCodes.FilesNotAllowed, (await AskAsync(w, order)).Error!.Code);
        w.Hub.Answer = null;
        Assert.True((await AskAsync(w, order)).Ok);
        Assert.Equal(2, await UsedAsync(w, order));
    }

    [Fact]
    public async Task Our_own_time_limit_counts_the_call()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Hub.Answer = async _ => { await release.Task; return TestAiHub.Error(503, "provider_off"); };
        w.Ai.OrderTimeout = TimeSpan.FromSeconds(2);
        Assert.Equal(AiCodes.Unavailable, (await AskAsync(w, order)).Error!.Code);
        release.SetResult();
        Assert.Equal(1, await UsedAsync(w, order));
        Assert.Null((await ReadAsync(w, order, w.AdminId))!.ResumeAt);
    }

    [Fact]
    public async Task A_hub_that_cannot_be_reached_gives_the_call_back_and_puts_the_order_off()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 3)).Value;
        Assert.True((await w.ConnectAsync("http://127.0.0.1:1", null, TestAiHub.Key)).Ok);      // nothing listens there
        var until = w.Clock.GetUtcNow().AddMinutes(10);
        Assert.Equal(until, (await Assert.ThrowsAsync<JobLaterException>(() => AskAsync(w, order))).Until);
        Assert.Equal(0, await UsedAsync(w, order));
        Assert.Equal(until, (await ReadAsync(w, order, w.AdminId))!.ResumeAt!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal(AiCodes.Unavailable, (await w.AskAsync()).Error!.Code);                    // a normal call answers as before
    }

    [Fact]
    public async Task A_start_that_is_rolled_back_leaves_no_order_and_no_job()
    {
        await using var w = await CreateAsync();
        await using (var tx = await SqlTx.BeginAsync(w.Db.Data, Ct))
        {
            Assert.True((await Orders(w).StartAsync(tx, w.AdminId, "test.big", 3, Ct)).Ok);
            await QueueAsync(w, tx);
            await tx.RollbackAsync();
        }
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select (select count(*) from ai_orders) + (select count(*) from jobs)"));
    }

    [Fact]
    public async Task A_call_cut_off_by_a_restart_counts_and_the_job_taken_again_never_passes_the_number()
    {
        await using var w = await CreateAsync();
        var order = (await StartAsync(w, 2)).Value;
        await using (var tx = await SqlTx.BeginAsync(w.Db.Data, Ct)) { await QueueAsync(w, tx); await tx.CommitAsync(Ct); }
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Hub.Answer = async _ => { reached.TrySetResult(); await release.Task; return TestAiHub.Error(503, "provider_off"); };
        var results = new List<string>();
        var handler = new Handler(async (_, ct) =>
        {
            // two calls are wanted; a run takes up where the stored results end
            while (results.Count < 2)
            {
                var answer = await w.Ai.InOrder(order).AskAsync("test.ask", "system", "text", ct: ct);
                if (!answer.Ok) { results.Add(answer.Error!.Code); return; }
                results.Add(answer.Value);
            }
        });

        using var process = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var lost = Worker(w, handler).RunOnceAsync(process.Token);       // the first process: its call hangs, and it never finishes its job
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Equal(1, await UsedAsync(w, order));
        w.Hub.Answer = null;
        w.Clock.Advance(Jobs.DefaultLease + TimeSpan.FromSeconds(1));
        Assert.True(await Worker(w, handler).RunOnceAsync(Ct));          // the lease ran out: taken again
        Assert.Equal([w.Hub.Text, AiCodes.OrderSpent], results);         // the lost call counted, so one is left
        Assert.Equal(2, await UsedAsync(w, order));
        Assert.Equal(2, w.Hub.Chats.Count);

        await process.CancelAsync();
        release.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lost);
        Assert.Equal(2, await UsedAsync(w, order));
    }
}
