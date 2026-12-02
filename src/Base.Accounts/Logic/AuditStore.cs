using Base.Data;
using Npgsql;

namespace Base.Accounts;

/// <summary>
/// The security history of the accounts (AUTH-10): who, what, when, from where. Short event codes only; never a password, a code or a key.
/// The newest <see cref="Keep"/> entries stay.
/// </summary>
public sealed class AuditStore(NpgsqlDataSource db, TimeProvider time)
{
    public const int Keep = 2000;

    /// <summary>The event of one call through the tool door (TOOL-05) and how many of those lines stay: an AI that calls often must not push the sign-ins and the changes of the account out of the history.</summary>
    public const string ToolCallEvent = "tool.call";
    public const int KeepToolCalls = 500;

    public async Task AddAsync(string userName, string evt, string? ip = null, string? detail = null, CancellationToken ct = default)
    {
        await db.ExecAsync("insert into account_audit (at, user_name, event, detail, ip) values ($1, $2, $3, $4, $5)", ct, time.GetUtcNow(), Cut(userName, 40)!, Cut(evt, 40)!, Cut(detail, 400), Cut(ip, 60));
        await db.ExecAsync("delete from account_audit where id < coalesce((select min(id) from (select id from account_audit order by id desc limit $1) k), 0)", ct, Keep);
    }

    /// <summary>The same entry, written inside the transaction of a write service: it commits or rolls back with the rest of the call (a step that is refused leaves no entry that says it happened).</summary>
    public async Task AddAsync(SqlTx tx, string userName, string evt, string? ip = null, string? detail = null, CancellationToken ct = default)
    {
        await tx.ExecAsync("insert into account_audit (at, user_name, event, detail, ip) values ($1, $2, $3, $4, $5)", ct, time.GetUtcNow(), Cut(userName, 40)!, Cut(evt, 40)!, Cut(detail, 400), Cut(ip, 60));
        await tx.ExecAsync("delete from account_audit where id < coalesce((select min(id) from (select id from account_audit order by id desc limit $1) k), 0)", ct, Keep);
    }

    /// <summary>The same entry on a connection and in a transaction the caller owns (the exchange of connect: the entry and the key commit or fail together).</summary>
    public async Task AddAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string userName, string evt, string? ip, string? detail, CancellationToken ct)
    {
        await conn.ExecAsync(tx, "insert into account_audit (at, user_name, event, detail, ip) values ($1, $2, $3, $4, $5)", ct, time.GetUtcNow(), Cut(userName, 40)!, Cut(evt, 40)!, Cut(detail, 400), Cut(ip, 60));
        await conn.ExecAsync(tx, "delete from account_audit where id < coalesce((select min(id) from (select id from account_audit order by id desc limit $1) k), 0)", ct, Keep);
    }

    /// <summary>
    /// One line for one call through the tool door (TOOL-05): the person, and in the detail how it came, the client, the tool and the result code (<c>via=token client=Laptop tool=read_items result=ok</c>). Never a value or an answer: the caller passes
    /// short words and nothing else. For a write that RAN (TOOL-03) two more words: <paramref name="mode"/> (<c>approved</c>, <c>freed</c> or <c>do_and_tell</c>, how it came to run) and <paramref name="id"/>, the id of the thing it made or changed (a Guid
    /// the app made, never text a person or a model typed), so the person can find it again and an undo knows what to undo. A call that came with the hub's statement also has <paramref name="cli"/>, the id of the client the hub named (<c>cli=ai</c>, after the client's name), and always a <paramref name="mode"/>: how it came to run, or the mode the statement claimed when it did not run. The newest <see cref="KeepToolCalls"/> such lines stay, and the general trim is not run, so a flood of calls can never take more than
    /// that many places of the <see cref="Keep"/>.
    /// </summary>
    public async Task AddToolCallAsync(string userName, string via, string client, string tool, string result, string? ip = null, string? mode = null, Guid? id = null, CancellationToken ct = default, string? cli = null) =>
        // ONE statement, so one trip (the door counts it): the new line, and the trim of the older ones to one fewer than the limit (the new line is not seen by the trim, which runs on the same snapshot)
        await db.ExecAsync("""
            with added as (insert into account_audit (at, user_name, event, detail, ip) values ($1, $2, $3, $4, $5) returning id)
            delete from account_audit where event = $3 and id < coalesce((select min(id) from (select id from account_audit where event = $3 order by id desc limit $6) k), 0)
            """, ct, time.GetUtcNow(), Cut(userName, 40)!, ToolCallEvent,
            Cut($"via={via} client={client}{(cli is null ? "" : " cli=" + cli)} tool={tool} result={result}{(mode is null ? "" : " mode=" + mode)}{(id is { } made ? " id=" + made.ToString("D") : "")}", 400), Cut(ip, 60), KeepToolCalls - 1);

    /// <summary>The event that says a person undid a call of an AI from the activity page: its detail is <c>of=&lt;id of the line&gt; tool=&lt;tool&gt;</c>. It is written before the undo runs, so a second press finds it and does nothing (see <see cref="ClaimUndoAsync"/>).</summary>
    public const string ToolUndoEvent = "tool.undo";

    /// <summary>
    /// Claims the undo of one line of the person's own tool calls inside the caller's transaction: true when the line is theirs, says <c>mode=do_and_tell</c>, has an id and was not claimed before, and the marker <see cref="ToolUndoEvent"/> is written; false
    /// otherwise (somebody else's line, no such line, not undoable, or already undone). Two presses at once cannot both claim it (an advisory lock on the line). Returns the tool and the id the line names.
    /// </summary>
    public async Task<(string Tool, Guid Id)?> ClaimUndoAsync(SqlTx tx, string userName, long line, string? ip, CancellationToken ct)
    {
        await tx.ExecAsync("select pg_advisory_xact_lock(hashtextextended('tool.undo:' || $1::text, 0))", ct, line);
        var rows = await tx.QueryAsync("select detail from account_audit where id = $1 and user_name = $2 and event = $3", static r => r.GetString(0), ct, line, userName, ToolCallEvent);
        if (rows.Count != 1) return null;
        var d = Details(rows[0]);
        if (d.GetValueOrDefault("mode") != "do_and_tell" || d.GetValueOrDefault("result") != "ok" || d.GetValueOrDefault("tool") is not { } tool || !Guid.TryParse(d.GetValueOrDefault("id"), out var id)) return null;
        var claimed = await tx.QueryAsync("select 1 from account_audit where user_name = $1 and event = $2 and detail like $3", static r => r.GetInt32(0), ct, userName, ToolUndoEvent, $"of={line} %");
        if (claimed.Count > 0) return null;
        await AddAsync(tx, userName, ToolUndoEvent, ip, $"of={line} tool={tool}", ct);
        return (tool, id);
    }

    /// <summary>Takes the marker of a claimed undo back inside the caller's transaction, when the undo itself failed: the person may press again.</summary>
    public async Task ReleaseUndoAsync(SqlTx tx, string userName, long line, CancellationToken ct) =>
        await tx.ExecAsync("delete from account_audit where user_name = $1 and event = $2 and detail like $3", ct, userName, ToolUndoEvent, $"of={line} %");

    /// <summary>The words <c>key=value</c> of a detail of the tool door, by key (a value has no space; a word without <c>=</c> is skipped).</summary>
    public static Dictionary<string, string> Details(string detail)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var word in detail.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (word.IndexOf('=') is > 0 and var eq) d.TryAdd(word[..eq], word[(eq + 1)..]);
        return d;
    }

    /// <summary>The tool calls and the undos of ONE person, newest first (the page "what my AI did"): by the person's name, never another's.</summary>
    public const string ToolActivitySql = "select id, at, user_name, event, detail, ip from account_audit where user_name = $1 and event in ('tool.call', 'tool.undo') order by id desc limit $2";

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    public static AuditEntry Read(NpgsqlDataReader r) => new(r.GetInt64(0), r.Time(1), r.GetString(2), r.GetString(3), r.TextOrNull(4), r.TextOrNull(5));

    /// <summary>The newest entries of one person.</summary>
    public async Task<IReadOnlyList<AuditEntry>> ListForUserAsync(string userName, int limit, CancellationToken ct = default) =>
        await db.QueryAsync(ListForUserSql, Read, ct, userName, Math.Clamp(limit, 1, 200));

    /// <summary>The statement of <see cref="ListForUserAsync"/>, for the 1.0 services that read a history on the request's read connection.</summary>
    internal const string ListForUserSql = "select id, at, user_name, event, detail, ip from account_audit where user_name = $1 order by id desc limit $2";

    /// <summary>The history of one person by their id (the name is found inside the statement), for the page read of an administrator's view of a person.</summary>
    internal const string ListForPersonSql = "select id, at, user_name, event, detail, ip from account_audit where user_name = (select name from users where id = $1) order by id desc limit $2";

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(int limit, CancellationToken ct = default) =>
        await db.QueryAsync("select id, at, user_name, event, detail, ip from account_audit order by id desc limit $1", Read, ct, Math.Clamp(limit, 1, 200));
}
