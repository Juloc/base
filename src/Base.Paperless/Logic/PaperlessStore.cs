using System.Text.Json;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Npgsql;

namespace Base.Paperless;

internal sealed record PaperlessSearchRow(bool Enabled, string Pattern, string Text, DateTimeOffset? CursorModified, long CursorId, string CursorTypes, DateTimeOffset? RunStarted, DateTimeOffset? RunHorizon);

internal sealed record PaperlessRecord(long Id, string State, int Tries, string Title, DateOnly? Created, DateTimeOffset? Modified);

/// <summary>A connection that is ready for a call.</summary>
internal sealed record PaperlessOpen(PaperlessTarget Target);

/// <summary>The statements of the reader. Every one that reads or writes a person's rows names the person (DATA-03).</summary>
public sealed partial class PaperlessStore(NpgsqlDataSource db, RowSecret secrets)
{
    internal const string TokenTable = "paperless_connections.token_sealed";

    internal NpgsqlDataSource Data => db;

    [GeneratedRegex("^[a-z0-9_-]{1,40}$")]
    private static partial Regex Kind();

    internal static bool KindShape(string? id) => id is not null && Kind().IsMatch(id);

    internal async Task<(Uri? Address, string? Networks, int Interval)> SetupAsync(CancellationToken ct)
    {
        var values = (await db.QueryAsync("select key, value::text from instance_settings where key = any($1)", static r => (r.GetString(0), r.GetString(1)), ct,
            (object)new[] { PaperlessModule.AddressKey, PaperlessModule.NetworksKey, PaperlessModule.IntervalKey })).ToDictionary(x => x.Item1, x => x.Item2);
        var networks = values.TryGetValue(PaperlessModule.NetworksKey, out var n) ? string.Join('\n', JsonSerializer.Deserialize<string[]>(n)!) : null;
        var address = values.TryGetValue(PaperlessModule.AddressKey, out var a) ? PaperlessAddress.Parse(JsonSerializer.Deserialize<string>(a), networks) is { Ok: true } parsed ? parsed.Value : null : null;
        var interval = values.TryGetValue(PaperlessModule.IntervalKey, out var i) && int.TryParse(i, out var minutes) ? minutes : PaperlessModule.DefaultIntervalMinutes;
        return (address, networks, interval);
    }

    internal async Task<(string BaseUrl, string Token)?> ConnectionAsync(Guid person, CancellationToken ct) =>
        (await db.QueryAsync("select base_url, token_sealed from paperless_connections where user_id = $1", static r => (r.GetString(0), r.GetString(1)), ct, person)) is [var row] ? row : null;

    internal string? Token(Guid person, string sealedText) => secrets.Open(TokenTable, person, sealedText);

    internal string Seal(Guid person, string token) => secrets.Seal(TokenTable, person, token);

    /// <summary>The target of a person's calls: the installation's address and the opened token; the token goes only to the address it was stored with.</summary>
    internal async Task<Result<PaperlessOpen>> OpenAsync(Guid person, CancellationToken ct)
    {
        var setup = await SetupAsync(ct);
        if (setup.Address is null) return Error.Invalid(PaperlessCodes.NoAddress, "No address of a Paperless is set.");
        if (await ConnectionAsync(person, ct) is not { } connection) return Error.NotFound(PaperlessCodes.NotConnected, "There is no connection.");
        if (connection.BaseUrl != setup.Address.AbsoluteUri || Token(person, connection.Token) is not { } token) return Error.Invalid(PaperlessCodes.TokenRequired, "The token has to be entered again.");
        return new PaperlessOpen(new PaperlessTarget(setup.Address, token, setup.Networks));
    }

    internal const string SearchSql = "select enabled, type_pattern, text_filter, cursor_modified, cursor_id, cursor_types, run_started, run_horizon from paperless_searches where user_id = $1 and kind = $2";

    internal async Task<PaperlessSearchRow?> SearchAsync(Guid person, string kind, CancellationToken ct) =>
        (await db.QueryAsync(SearchSql, static r => new PaperlessSearchRow(r.GetBoolean(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.Time(3), r.GetInt64(4), r.GetString(5),
            r.IsDBNull(6) ? null : r.Time(6), r.IsDBNull(7) ? null : r.Time(7)), ct, person, kind)) is [var row] ? row : null;

    private const string RecordColumns = "document_id, state, tries, title, created, modified";

    private static PaperlessRecord ReadRecord(NpgsqlDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetInt32(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetFieldValue<DateOnly>(4), r.IsDBNull(5) ? null : r.Time(5));

    internal async Task<PaperlessRecord?> RecordAsync(Guid person, string kind, long id, CancellationToken ct) =>
        (await db.QueryAsync($"select {RecordColumns} from paperless_documents where user_id = $1 and kind = $2 and document_id = $3", ReadRecord, ct, person, kind, id)) is [var row] ? row : null;

    internal async Task<IReadOnlyList<PaperlessRecord>> PendingAsync(Guid person, string kind, DateTimeOffset before, int limit, CancellationToken ct) =>
        await db.QueryAsync($"select {RecordColumns} from paperless_documents where user_id = $1 and kind = $2 and state in ('waiting', 'again') and updated_at < $3 order by document_id limit $4",
            ReadRecord, ct, person, kind, before, limit);

    /// <summary>Writes what became of a document; nothing when the search is gone (disconnected while a job ran).</summary>
    internal static ValueTask<int> SaveRecordAsync(SqlTx tx, Guid person, string kind, PaperlessRecord record, string? code, DateTimeOffset now, CancellationToken ct) =>
        tx.ExecAsync("""
            insert into paperless_documents (user_id, kind, document_id, state, code, tries, title, created, modified, updated_at)
            select $1, $2, $3, $4, $5, $6, $7, $8, $9, $10 where exists (select 1 from paperless_searches where user_id = $1 and kind = $2)
            on conflict (user_id, kind, document_id) do update set state = excluded.state, code = excluded.code, tries = excluded.tries, title = excluded.title,
              created = coalesce(excluded.created, paperless_documents.created), modified = coalesce(excluded.modified, paperless_documents.modified), updated_at = excluded.updated_at
            """, ct, person, kind, record.Id, record.State, code, record.Tries, record.Title, record.Created, record.Modified, now);
}
