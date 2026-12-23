using System.Collections.Concurrent;
using System.Text.Json;
using Base.Core;
using Base.Data;
using Base.Paperless;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The optional Paperless reader (decision 916) inside the start app, against a throwaway PostgreSQL and a made-up Paperless: every person has their own connection, searches, records and files; a run loses and repeats nothing; the token shows up nowhere.
/// </summary>
public class PaperlessTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly MadeUpPaperless _server = new();
    private readonly Consumer _consumer = new();
    private readonly PaperlessOptions _options = new("items.read", [new PaperlessKind("receipt", "catalog.paperless.receipts", "rechnung")]);
    private TestDb _db = null!;
    private StartAppKit _kit = null!;

    private sealed class Consumer : IPaperlessConsumer
    {
        public string Kind => "receipt";
        public ConcurrentQueue<(Guid Person, long Id)> Seen { get; } = new();
        public Func<PaperlessFind, CancellationToken, Task<PaperlessVerdict>> Take { get; set; } = (_, _) => Task.FromResult(PaperlessVerdict.Taken);

        public async Task<PaperlessVerdict> TakeAsync(PaperlessFind find, CancellationToken ct)
        {
            var verdict = await Take(find, ct);
            Seen.Enqueue((find.Person, find.Summary.Id));
            return verdict;
        }

        public int TimesOf(long id) => Seen.Count(s => s.Id == id);
    }

    public async ValueTask InitializeAsync()
    {
        _db = await TestDb.CreateAsync();
        _kit = await StartAppKit.StartAsync(_db,
            options: o => o with { PartAssemblies = [PaperlessModule.Assembly], Migrations = [.. o.Migrations, PaperlessModule.Migrations], UsesJobs = true, Settings = [.. o.Settings, .. PaperlessModule.Settings] },
            configure: b =>
            {
                b.Services.AddSingleton<IPaperlessSource>(new PaperlessClient(new RecordingTime(), _ => _server.Handler));
                b.Services.AddPaperless(_options);
                b.Services.AddSingleton<IPaperlessConsumer>(_consumer);
            });
        Worker.Paused = true;
        await _db.ExecAsync("insert into instance_settings (key, value) values ('paperless.address', '\"https://paperless.example.com/\"')");
    }

    public async ValueTask DisposeAsync()
    {
        await _kit.DisposeAsync();
        await _db.DisposeAsync();
    }

    private JobWorker Worker => _kit.App.Services.GetRequiredService<JobWorker>();

    private async Task<Result<TOut>> CallAsync<TIn, TOut>(Guid user, Service<TIn, TOut> service, TIn input)
    {
        var caller = new Caller(user, "member", "Test Person", "en", "auto", null, Guid.NewGuid(), "t", false);
        if (service.Check(input) is { } wrong) return wrong;
        if (service.Info.Op == Op.Execute) return await service.Execute(new Call<TIn>(input, caller, Ct).WithWrote(static () => { }));
        if (service.Info.Op == Op.Read)
        {
            await using var sql = new SqlScope(_db.Data);
            return await service.Execute(new Call<TIn>(input, caller, sql, Ct));
        }
        await using var tx = await SqlTx.BeginAsync(_db.Data, Ct);
        var result = await service.Execute(new Call<TIn>(input, caller, tx, Ct));
        if (result.Ok) await tx.CommitAsync(Ct); else await tx.RollbackAsync();
        return result;
    }

    private Task<Result<TOut>> CallAsync<TService, TIn, TOut>(Guid user, TIn input) where TService : Service<TIn, TOut> => CallAsync(user, _kit.App.Services.GetRequiredService<TService>(), input);

    private Task<Result<PaperlessState>> StateAsync(Guid user) => CallAsync<ReadPaperlessState, None, PaperlessState>(user, default);

    private async Task<Guid> PersonAsync(string name, bool connected = true)
    {
        var person = (await _kit.AddPersonAsync(name, "member")).Id;
        if (!connected) return person;
        Assert.True((await CallAsync<ConnectPaperless, ConnectPaperlessInput, None>(person, new(MadeUpPaperless.Token))).Ok);
        Assert.True((await CallAsync<SavePaperlessSearch, SavePaperlessSearchInput, None>(person, new("receipt", true))).Ok);
        return person;
    }

    private async Task FetchAsync(Guid person)
    {
        Assert.True((await CallAsync<FetchPaperlessNow, FetchPaperlessInput, FetchPaperlessAnswer>(person, new())).Ok);
        await RunJobsAsync();
    }

    private async Task<int> RunJobsAsync()
    {
        var ran = 0;
        // the loop of the host may have been in its first round when it was paused and hold a job of ours: that one is waited for
        do while (await Worker.RunOnceAsync(Ct)) ran++;
        while (await _db.ScalarAsync<bool>("select exists (select 1 from jobs where state = 'running')") && await PauseAsync());
        _kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(1));
        return ran;
    }

    private static async Task<bool> PauseAsync()
    {
        await Task.Delay(20, Ct);
        return true;
    }

    private Task<string> StateOfAsync(Guid person, long id) => _db.ScalarAsync<string>("select state from paperless_documents where user_id = $1 and document_id = $2", person, id);

    [Fact]
    public async Task A_person_gets_their_own_connection_searches_records_and_files_and_the_token_shows_up_nowhere()
    {
        _server.Add(1, "Corner shop");
        _server.Add(2, "Not a receipt", type: 2);
        _consumer.Take = async (find, ct) =>
        {
            var saved = await find.SaveOriginalAsync(ownerKey: "receipt:" + find.Summary.Id, ct: ct);
            Assert.True(saved.Ok);
            Assert.DoesNotContain(MadeUpPaperless.Token, find.ToString()!);
            return PaperlessVerdict.Taken;
        };
        var a = await PersonAsync("Test A");
        var b = await PersonAsync("Test B", connected: false);
        await FetchAsync(a);

        Assert.Equal([(a, 1L)], _consumer.Seen);
        Assert.Equal(1L, await _db.ScalarAsync<long>("select count(*) from files where user_id = $1 and owner_key = 'receipt:1'", a));
        Assert.Equal(0L, await _db.ScalarAsync<long>("select count(*) from files where user_id <> $1", a));

        // B sees nothing of A's and cannot act on it
        var other = (await StateAsync(b)).Value;
        Assert.False(other.Connected);
        Assert.All(other.Searches, s => Assert.Equal((false, 0, 0), (s.Enabled, s.Seen, s.Failures.Count)));
        Assert.Equal(PaperlessCodes.NotConnected, (await CallAsync<PreviewPaperless, PreviewPaperlessInput, PaperlessPreview>(b, new("receipt"))).Error!.Code);
        Assert.Equal(ErrorKind.NotFound, (await CallAsync<RetryPaperlessDocument, RetryPaperlessInput, None>(b, new("receipt", 1))).Error!.Kind);
        Assert.Equal(0, (await CallAsync<FetchPaperlessNow, FetchPaperlessInput, FetchPaperlessAnswer>(b, new())).Value.Queued);
        Assert.Equal(ErrorKind.NotFound, (await CallAsync<DisconnectPaperless, None, None>(b, default)).Error!.Kind);
        Assert.Equal("taken", await StateOfAsync(a, 1));

        // the token is in no answer, no log, no record and not in the clear in the database; the input does not print it
        var mine = (await StateAsync(a)).Value;
        var response = await _kit.Client.SendAsync(_kit.Get("/api/paperless", (await _kit.AddPersonAsync("Test C", "member")).Token), Ct);
        var preview = (await CallAsync<PreviewPaperless, PreviewPaperlessInput, PaperlessPreview>(a, new("receipt"))).Value;
        Assert.True(preview.Items.Single().AlreadyHere);
        var said = JsonSerializer.Serialize(mine) + JsonSerializer.Serialize(preview) + await response.Content.ReadAsStringAsync(Ct) + _kit.Logs.All + new ConnectPaperlessInput(MadeUpPaperless.Token)
            + new PaperlessTarget(new Uri("https://paperless.example.com/"), MadeUpPaperless.Token)
            + await _db.ScalarAsync<string>("select token_sealed from paperless_connections where user_id = $1", a);
        Assert.DoesNotContain(MadeUpPaperless.Token, said);
        Assert.DoesNotContain("paperless.example.com", JsonSerializer.Serialize(mine));
        // only GET, ever
        Assert.All(_server.Handler.Requests, r => Assert.Equal("GET", r.Method));

        // disconnect forgets token, searches and records; what was taken stays
        Assert.True((await CallAsync<DisconnectPaperless, None, None>(a, default)).Ok);
        foreach (var table in new[] { "paperless_connections", "paperless_searches", "paperless_documents" })
            Assert.Equal(0L, await _db.ScalarAsync<long>($"select count(*) from {table} where user_id = $1", a));
        Assert.Equal(1L, await _db.ScalarAsync<long>("select count(*) from files where user_id = $1", a));
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_a_first_import_loses_nothing_and_takes_nothing_twice()
    {
        for (var i = 1; i <= 25; i++) _server.Add(i, "d" + i);
        var a = await PersonAsync("Test A");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _consumer.Take = (find, ct) =>
        {
            if (find.Summary.Id == 7 && !stop.IsCancellationRequested) { stop.Cancel(); ct.ThrowIfCancellationRequested(); }
            return Task.FromResult(PaperlessVerdict.Taken);
        };
        Assert.True((await CallAsync<FetchPaperlessNow, FetchPaperlessInput, FetchPaperlessAnswer>(a, new())).Ok);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Worker.RunOnceAsync(stop.Token));

        var ran = await RunJobsAsync();

        Assert.True(ran > 1, "one job takes a bounded batch and queues the next");
        Assert.Equal(Enumerable.Range(1, 25).Select(i => (long)i), _consumer.Seen.Select(s => s.Id).Order());
        Assert.Equal(25L, await _db.ScalarAsync<long>("select count(*) from paperless_documents where state = 'taken'"));
    }

    [Fact]
    public async Task A_changed_document_comes_again_only_when_it_was_not_taken_or_rejected()
    {
        _server.Add(1, "taken");
        _server.Add(2, "rejected");
        _server.Add(3, "failing");
        _consumer.Take = (find, _) => Task.FromResult(find.Summary.Id switch { 1 => PaperlessVerdict.Taken, 2 => PaperlessVerdict.Rejected, _ => PaperlessVerdict.Again("receipt.no_total") });
        var a = await PersonAsync("Test A");
        for (var i = 0; i < 4; i++) await FetchAsync(a);
        Assert.Equal((1, 1, 3), (_consumer.TimesOf(1), _consumer.TimesOf(2), _consumer.TimesOf(3)));
        Assert.Equal("failed", await StateOfAsync(a, 3));

        foreach (var id in new[] { 1L, 2, 3 }) _server.Change(id);
        _consumer.Take = (_, _) => Task.FromResult(PaperlessVerdict.Taken);
        await FetchAsync(a);
        await FetchAsync(a);

        Assert.Equal((1, 1, 4), (_consumer.TimesOf(1), _consumer.TimesOf(2), _consumer.TimesOf(3)));
        Assert.Equal("taken", await StateOfAsync(a, 3));
    }

    [Fact]
    public async Task Again_is_tried_three_times_and_then_failed_with_its_code_until_the_person_asks()
    {
        _server.Add(1, "hard to read");
        _consumer.Take = (_, _) => Task.FromResult(PaperlessVerdict.Again("receipt.no_total"));
        var a = await PersonAsync("Test A");

        for (var i = 0; i < 5; i++) await FetchAsync(a);

        Assert.Equal(3, _consumer.TimesOf(1));
        var failure = (await StateAsync(a)).Value.Searches.Single().Failures.Single();
        Assert.Equal((1L, "receipt.no_total"), (failure.DocumentId, failure.Code));

        Assert.True((await CallAsync<RetryPaperlessDocument, RetryPaperlessInput, None>(a, new("receipt", 1))).Ok);
        await RunJobsAsync();
        Assert.Equal(4, _consumer.TimesOf(1));
        Assert.Equal("again", await StateOfAsync(a, 1));
    }

    [Fact]
    public async Task A_document_that_cannot_be_read_while_the_server_works_fails_and_the_next_one_arrives()
    {
        for (var i = 1; i <= 8; i++) _server.Add(i, "d" + i);
        _server.Broken.Add(7);
        var a = await PersonAsync("Test A");

        for (var i = 0; i < 3; i++) await FetchAsync(a);

        Assert.Equal(1, _consumer.TimesOf(8));
        Assert.Equal("failed", await StateOfAsync(a, 7));
        Assert.Equal((7L, PaperlessCodes.Unreachable), (await StateAsync(a)).Value.Searches.Single().Failures.Select(f => (f.DocumentId, f.Code)).Single());
    }

    [Fact]
    public async Task A_server_that_is_down_stops_the_run_and_records_nothing()
    {
        _server.Add(1, "d1");
        var a = await PersonAsync("Test A");
        _server.Add(2, "d2");
        _consumer.Take = (_, _) => { _server.Down = true; return Task.FromResult(PaperlessVerdict.Taken); };

        await FetchAsync(a);

        Assert.Equal(1L, await _db.ScalarAsync<long>("select count(*) from paperless_documents"));
        Assert.Equal(PaperlessCodes.Unreachable, (await StateAsync(a)).Value.Searches.Single().LastError);
    }

    [Fact]
    public async Task A_document_over_its_time_limit_is_tried_again_and_the_next_one_arrives()
    {
        _server.Add(1, "slow");
        _server.Add(2, "quick");
        _options.DocumentLimit = TimeSpan.FromMilliseconds(500);
        _consumer.Take = async (find, _) =>
        {
            // a consumer that does not watch its token
            if (find.Summary.Id == 1) await Task.Delay(TimeSpan.FromSeconds(3), Ct);
            return PaperlessVerdict.Taken;
        };
        var a = await PersonAsync("Test A");

        await FetchAsync(a);

        Assert.Equal(("again", "taken"), (await StateOfAsync(a, 1), await StateOfAsync(a, 2)));
        Assert.Equal(PaperlessCodes.TooSlow, await _db.ScalarAsync<string>("select code from paperless_documents where document_id = 1"));
    }

    [Fact]
    public async Task Two_jobs_of_one_search_at_once_hand_each_document_over_once()
    {
        for (var i = 1; i <= 3; i++) _server.Add(i, "d" + i);
        var a = await PersonAsync("Test A");
        var runner = _kit.App.Services.GetServices<IJobHandler>().Single(h => h.Kind == "paperless.run");
        var job = new JobContext(0, "paperless.run", "test", JsonSerializer.SerializeToElement(new PaperlessJob(a, "receipt", 0), new JsonSerializerOptions(JsonSerializerDefaults.Web)), 1);
        var second = false;
        _consumer.Take = async (_, _) =>
        {
            if (!second)
            {
                second = true;
                await runner.RunAsync(job, Ct);
                Assert.Empty(_consumer.Seen);
            }
            return PaperlessVerdict.Taken;
        };

        await runner.RunAsync(job, Ct);

        Assert.Equal([1L, 2, 3], _consumer.Seen.Select(s => s.Id));
        // the second one is looked at again later, so nothing that was asked for is lost
        Assert.Equal(1L, await _db.ScalarAsync<long>("select count(*) from jobs where key like '%.later%' and state = 'waiting'"));
    }

    [Fact]
    public async Task A_new_connection_while_a_document_is_taken_gets_no_record_and_no_place_of_the_old_one()
    {
        _server.Add(1, "d1");
        _server.Add(2, "d2");
        var a = await PersonAsync("Test A");
        _consumer.Take = async (_, _) =>
        {
            Assert.True((await CallAsync<ConnectPaperless, ConnectPaperlessInput, None>(a, new(MadeUpPaperless.Token))).Ok);
            return PaperlessVerdict.Taken;
        };

        await FetchAsync(a);

        Assert.Single(_consumer.Seen);
        Assert.Equal(0L, await _db.ScalarAsync<long>("select count(*) from paperless_documents"));
        Assert.Equal(0L, await _db.ScalarAsync<long>("select cursor_id from paperless_searches where user_id = $1", a));
    }

    [Fact]
    public async Task Trying_again_with_the_search_off_is_refused_and_the_document_stays_listed()
    {
        _server.Add(1, "hard to read");
        _consumer.Take = (_, _) => Task.FromResult(PaperlessVerdict.Again("receipt.no_total"));
        var a = await PersonAsync("Test A");
        for (var i = 0; i < 3; i++) await FetchAsync(a);
        Assert.True((await CallAsync<SavePaperlessSearch, SavePaperlessSearchInput, None>(a, new("receipt", false))).Ok);

        var refused = await CallAsync<RetryPaperlessDocument, RetryPaperlessInput, None>(a, new("receipt", 1));

        Assert.Equal(PaperlessCodes.SearchOff, refused.Error!.Code);
        Assert.Equal("failed", await StateOfAsync(a, 1));
    }

    [Fact]
    public async Task Nothing_is_fetched_for_a_person_who_is_blocked()
    {
        _server.Add(1, "d1");
        var a = await PersonAsync("Test A");
        await _db.ExecAsync("update users set state = 'blocked' where id = $1", a);
        var asked = _server.Handler.Calls;

        await FetchAsync(a);
        await _kit.App.Services.GetRequiredService<PaperlessScheduler>().TickAsync(Ct);

        Assert.Empty(_consumer.Seen);
        Assert.Equal(asked, _server.Handler.Calls);
        Assert.False(await Worker.RunOnceAsync(Ct));
    }

    [Fact]
    public void A_pattern_that_takes_too_long_is_stopped()
    {
        var names = new[] { new PaperlessName(1, new string('a', 40) + "!") };

        var result = PaperlessPatterns.Match("^(a+)+$", names);

        Assert.Equal(PaperlessCodes.PatternSlow, result.Error!.Code);
    }
}
