using Base.Core;
using Base.Data;
using Base.Web;
using Base.Web.Files;
using Microsoft.Extensions.Logging;

namespace Base.Paperless;

internal sealed record PaperlessJob(Guid Person, string Kind, int Step);

/// <summary>
/// The job of one search of one person (decision 916). A run looks at what was changed since the last full run, in the order of the id, and hands the new documents to the app's consumer; a job takes a bounded batch
/// (<see cref="Batch"/> documents) and queues the next one, so a first import never holds the app's other jobs for long. The place in the run is stored after every document, so a restart goes on where it was.
/// </summary>
internal sealed class PaperlessRunner : IJobHandler
{
    public const string JobKind = "paperless.run";
    public const int Batch = 10, MaxTake = 3, PageSize = 50;

    private readonly PaperlessOptions _options;
    private readonly PaperlessStore _store;
    private readonly IPaperlessSource _source;
    private readonly Dictionary<string, IPaperlessConsumer> _consumers;
    private readonly FileSaver _files;
    private readonly Jobs _jobs;
    private readonly TimeProvider _time;
    private readonly ILogger<PaperlessRunner> _log;

    public PaperlessRunner(PaperlessOptions options, PaperlessStore store, IPaperlessSource source, IEnumerable<IPaperlessConsumer> consumers, FileSaver files, Jobs jobs, TimeProvider time, ILogger<PaperlessRunner> log)
    {
        (_options, _store, _source, _files, _jobs, _time, _log) = (options, store, source, files, jobs, time, log);
        _consumers = consumers.ToDictionary(c => c.Kind, StringComparer.Ordinal);
        if (options.Kinds.FirstOrDefault(k => !_consumers.ContainsKey(k.Id)) is { } lonely) throw new InvalidOperationException($"The Paperless kind '{lonely.Id}' has no IPaperlessConsumer.");
    }

    string IJobHandler.Kind => JobKind;

    public TimeSpan Lease => TimeSpan.FromMinutes(5);

    internal static string Key(Guid person, string kind, string slot) => $"{person:N}.{kind}.{slot}";

    internal static ValueTask<bool> QueueAsync(Jobs jobs, SqlTx tx, Guid person, string kind, string slot, int step, CancellationToken ct) =>
        jobs.QueueAsync(tx, JobKind, Key(person, kind, slot), new PaperlessJob(person, kind, step), ct: ct);

    public Task RunAsync(JobContext job, CancellationToken ct) => job.PayloadAs<PaperlessJob>() is { } run && _options.Find(run.Kind) is not null ? RunAsync(run, ct) : Task.CompletedTask;

    private async Task RunAsync(PaperlessJob job, CancellationToken ct)
    {
        var (person, kind) = (job.Person, job.Kind);
        if (await _store.SearchAsync(person, kind, ct) is not { Enabled: true } search) return;
        var open = await _store.OpenAsync(person, ct);
        if (!open.Ok) { await FailedAsync(person, kind, open.Error!.Code, ct); return; }
        var target = open.Value.Target;

        IReadOnlyList<long> types = [];
        if (search.Pattern.Length > 0)
        {
            var names = await _source.NamesAsync(target, PaperlessNameKind.DocumentTypes, ct);
            if (!names.Ok) { await FailedAsync(person, kind, names.Error!.Code, ct); return; }
            var matched = PaperlessPatterns.Match(search.Pattern, names.Value);
            if (!matched.Ok) { await FailedAsync(person, kind, matched.Error!.Code, ct); return; }
            types = matched.Value;
            // no type, no search: without a filter every document would match. The place is kept
            if (types.Count == 0) { await NothingAsync(person, kind, ct); return; }
        }

        if (search.RunStarted is null)
        {
            // the newest change of all, taken before the run: whatever changes during the run is newer and belongs to the next one
            var newest = await _source.ListAsync(target, new PaperlessQuery(PageSize: 1) { NewestChangedFirst = true }, 1, ct);
            if (!newest.Ok) { await FailedAsync(person, kind, newest.Error!.Code, ct); return; }
            var horizon = newest.Value.Items.Count > 0 ? newest.Value.Items[0].Modified : null;
            var matched = string.Join(',', types);
            await ExecAsync("""
                update paperless_searches set run_started = $3, run_horizon = $4, run_new = 0, cursor_id = 0, cursor_types = $5,
                  cursor_modified = case when cursor_types = $5 then cursor_modified else null end
                where user_id = $1 and kind = $2 and run_started is null
                """, ct, person, kind, _time.GetUtcNow(), horizon, matched);
            if (await _store.SearchAsync(person, kind, ct) is not { } started) return;
            search = started;
        }

        var handled = 0;
        // first what waits: tried again after an earlier run, or asked for by the person
        foreach (var waiting in await _store.PendingAsync(person, kind, search.RunStarted!.Value, Batch, ct))
        {
            if (!await TakeAsync(job, search, target, null, waiting, cursor: null, ct)) return;
            handled++;
        }

        var cursor = search.CursorId;
        for (var page = 1; handled < Batch;)
        {
            var found = await _source.ListAsync(target, new PaperlessQuery(search.Text.Length > 0 ? search.Text : null, types, cursor, search.CursorModified, PageSize), page, ct);
            if (!found.Ok) { await FailedAsync(person, kind, found.Error!.Code, ct); return; }
            var fresh = found.Value.Items.Where(i => i.Id > cursor).OrderBy(i => i.Id).ToList();
            if (fresh.Count == 0)
            {
                // a server that ignores "id after" sends old pages: go on to the next one
                if (found.Value.NextPage is { } next) { page = next; continue; }
                await FinishAsync(person, kind, ct);
                return;
            }
            foreach (var item in fresh)
            {
                if (handled >= Batch) break;
                var record = await _store.RecordAsync(person, kind, item.Id, ct);
                // taken and rejected never come again, waiting ones are handled above; a failed one comes once more when it changed
                if (record is not null && !(record.State == "failed" && item.Modified > record.Modified))
                {
                    if (!await AdvanceAsync(person, kind, item.Id, ct)) return;
                }
                else
                {
                    if (!await TakeAsync(job, search, target, item, record is null ? null : record with { Tries = 0 }, item.Id, ct)) return;
                    handled++;
                }
                cursor = item.Id;
            }
            page = 1;
        }

        await using var tx = await SqlTx.BeginAsync(_store.Data, ct);
        await QueueAsync(_jobs, tx, person, kind, "more" + (job.Step % 2), job.Step + 1, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Hands one document over and records what became of it. False: the run stops (the Paperless is not usable, or the search is gone).</summary>
    private async Task<bool> TakeAsync(PaperlessJob job, PaperlessSearchRow search, PaperlessTarget target, PaperlessSummary? listed, PaperlessRecord? record, long? cursor, CancellationToken ct)
    {
        var id = listed?.Id ?? record!.Id;
        var document = await _source.GetAsync(target, id, ct);
        PaperlessVerdict verdict;
        var summary = document.Ok ? document.Value.Summary : listed;
        if (!document.Ok)
        {
            if (PaperlessCodes.Stops(document.Error!.Code)) { await FailedAsync(job.Person, job.Kind, document.Error.Code, ct); return false; }
            verdict = PaperlessVerdict.Again(document.Error.Code);
        }
        else
        {
            // the text filter once more, on what came: a server that does not know the filter must not hand everything over. A document the person asked for again is not filtered
            if (listed is not null && search.Text.Length > 0 && !summary!.Title.Contains(search.Text, StringComparison.OrdinalIgnoreCase)
                && document.Value.Content?.Contains(search.Text, StringComparison.OrdinalIgnoreCase) != true)
                return await AdvanceAsync(job.Person, job.Kind, id, ct);
            var find = new PaperlessFind(_source, target, _files, job.Person, job.Kind, document.Value);
            try { verdict = await _consumers[job.Kind].TakeAsync(find, ct); }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                _log.LogWarning("The Paperless consumer of {Kind} failed: {Error}", job.Kind, e.GetType().Name);
                verdict = PaperlessVerdict.Again(PaperlessCodes.ConsumerFailed);
            }
            finally { find.Close(); }
        }

        var tries = (record?.Tries ?? 0) + (verdict.Outcome == PaperlessOutcome.Again ? 1 : 0);
        var state = verdict.Outcome switch
        {
            PaperlessOutcome.Taken => "taken",
            PaperlessOutcome.Rejected => "rejected",
            _ when tries >= MaxTake => "failed",
            _ => "again",
        };
        var code = verdict.Outcome == PaperlessOutcome.Again ? Clean(verdict.Code) : null;
        var written = new PaperlessRecord(id, state, tries, summary?.Title ?? record?.Title ?? "", summary?.Created ?? record?.Created, summary?.Modified ?? record?.Modified);

        await using var tx = await SqlTx.BeginAsync(_store.Data, ct);
        await PaperlessStore.SaveRecordAsync(tx, job.Person, job.Kind, written, code, _time.GetUtcNow(), ct);
        var alive = await tx.ExecAsync("update paperless_searches set cursor_id = greatest(cursor_id, $3), run_new = run_new + $4 where user_id = $1 and kind = $2 and enabled",
            ct, job.Person, job.Kind, cursor ?? 0, verdict.Outcome == PaperlessOutcome.Taken ? 1 : 0) == 1;
        await tx.CommitAsync(ct);
        return alive;
    }

    /// <summary>A code of the app is kept only in the shape of a text key, so nothing else (an address, a token) can get into a column or a page.</summary>
    private static string Clean(string? code) =>
        code is { Length: > 0 and <= 60 } && code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_') ? code : PaperlessCodes.Failed;

    private async Task<bool> AdvanceAsync(Guid person, string kind, long id, CancellationToken ct) =>
        await ExecAsync("update paperless_searches set cursor_id = greatest(cursor_id, $3) where user_id = $1 and kind = $2 and enabled", ct, person, kind, id) == 1;

    private Task<int> FinishAsync(Guid person, string kind, CancellationToken ct) => ExecAsync("""
        update paperless_searches set cursor_modified = coalesce(run_horizon, cursor_modified), cursor_id = 0, run_started = null, run_horizon = null,
          last_run_at = $3, last_new = run_new, run_new = 0, last_error = null
        where user_id = $1 and kind = $2
        """, ct, person, kind, _time.GetUtcNow());

    private Task<int> NothingAsync(Guid person, string kind, CancellationToken ct) =>
        ExecAsync("update paperless_searches set run_started = null, run_horizon = null, cursor_id = 0, last_run_at = $3, last_new = 0, last_error = null where user_id = $1 and kind = $2", ct, person, kind, _time.GetUtcNow());

    /// <summary>The run stops with a code; its place is kept and the next run goes on.</summary>
    private Task<int> FailedAsync(Guid person, string kind, string code, CancellationToken ct) =>
        ExecAsync("update paperless_searches set last_run_at = $3, last_error = $4 where user_id = $1 and kind = $2", ct, person, kind, _time.GetUtcNow(), code);

    private Task<int> ExecAsync(string sql, CancellationToken ct, params object?[] args) => _store.Data.ExecAsync(sql, ct, args);
}
