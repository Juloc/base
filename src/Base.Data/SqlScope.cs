using System.Diagnostics;
using Npgsql;

namespace Base.Data;

/// <summary>
/// The reads of one request. It owns at most one read connection, opened with the first statement and not before (a page answered from memory
/// takes none), and gives it back when the request ends. Everything is counted: <see cref="Trips"/> (one send to the server),
/// <see cref="Statements"/> and <see cref="DbTime"/>, so a page that asks too often is seen by number, not by feeling.
/// There is no explicit <c>BEGIN</c> and <c>COMMIT</c>: a batch is one implicit transaction, and an explicit one would add a trip to every page.
/// </summary>
public sealed class SqlScope(NpgsqlDataSource read) : IAsyncDisposable
{
    private NpgsqlConnection? _conn;
    private long _ticks;

    public int Trips { get; private set; }
    public int Statements { get; private set; }
    public TimeSpan DbTime => Stopwatch.GetElapsedTime(0, _ticks);

    /// <summary>Starts a batch: several statements that travel to the server together.</summary>
    public SqlBatch Batch() => new(this);

    /// <summary>One statement, one trip. For a page with several reads use <see cref="Batch"/>.</summary>
    public async ValueTask<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> map, CancellationToken ct, params object?[] args)
    {
        var batch = Batch();
        var rows = batch.Add(sql, map, args);
        await batch.RunAsync(ct);
        return rows.Items;
    }

    internal async ValueTask SendAsync(NpgsqlBatch batch, List<SqlBatch.Part> parts, CancellationToken ct)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            _conn ??= await read.OpenConnectionAsync(ct);
            batch.Connection = _conn;
            Trips++;
            Statements += parts.Count;
            await using var r = await batch.ExecuteReaderAsync(ct);
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0 && !await r.NextResultAsync(ct)) throw new InvalidOperationException("The server sent fewer result sets than statements.");
                await parts[i].ReadAsync(r, ct);
            }
        }
        finally { _ticks += Stopwatch.GetTimestamp() - start; }
    }

    public ValueTask DisposeAsync() => _conn is { } c ? c.DisposeAsync() : ValueTask.CompletedTask;
}

/// <summary>
/// Statements for one trip. Parameters are positional ($1, $2, ...) and never glued into the text (DATA-01). Each statement has a row mapper that reads
/// by position; the rows are there after <see cref="RunAsync"/>, in the order the statements were added.
/// </summary>
public sealed class SqlBatch
{
    private readonly SqlScope _scope;
    private readonly NpgsqlBatch _batch = new();
    private readonly List<Part> _parts = [];
    private bool _sent;

    internal SqlBatch(SqlScope scope) => _scope = scope;

    public Rows<T> Add<T>(string sql, Func<NpgsqlDataReader, T> map, params object?[] args)
    {
        if (_sent) throw new InvalidOperationException("The batch was already sent.");
        var cmd = new NpgsqlBatchCommand(sql);
        foreach (var a in args) cmd.Parameters.Add(new NpgsqlParameter { Value = a ?? DBNull.Value });
        _batch.BatchCommands.Add(cmd);
        var rows = new Rows<T>(map);
        _parts.Add(rows);
        return rows;
    }

    public async ValueTask RunAsync(CancellationToken ct)
    {
        if (_sent) throw new InvalidOperationException("The batch was already sent.");
        _sent = true;
        if (_parts.Count == 0) return;
        await _scope.SendAsync(_batch, _parts, ct);
    }

    public abstract class Part
    {
        internal abstract ValueTask ReadAsync(NpgsqlDataReader r, CancellationToken ct);
    }

    /// <summary>The rows of one statement of a batch.</summary>
    public sealed class Rows<T>(Func<NpgsqlDataReader, T> map) : Part
    {
        public List<T> Items { get; } = [];

        internal override async ValueTask ReadAsync(NpgsqlDataReader r, CancellationToken ct)
        {
            while (await r.ReadAsync(ct)) Items.Add(map(r));
        }
    }
}
