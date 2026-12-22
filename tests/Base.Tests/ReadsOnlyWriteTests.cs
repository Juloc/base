using Base.Data;
using Npgsql;

namespace Base.Tests;

/// <summary>
/// A statement that looks like a write is stopped in a ReadsOnly flow BEFORE it is sent (decision 874): the row is not in the table afterwards, and the pooled connections still work. The pool holds two connections and every way
/// of sending is tried ten times, so a connection that is lost or left in a broken state shows as a timeout or an error.
/// </summary>
public sealed class ReadsOnlyWriteTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_write_of_a_reads_only_flow_never_reaches_the_table_and_the_pool_still_works()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await db.ExecAsync("create table row_check (id int)");
        var pooled = new NpgsqlConnectionStringBuilder(db.ConnectionString) { Pooling = true, MaxPoolSize = 2, Timeout = 5 }.ConnectionString;
        await using var sources = Database.CreatePair(pooled);
        var source = sources.Write;
        const string insert = "insert into row_check (id) values (1)";

        var ways = new Dictionary<string, Func<Task>>
        {
            ["a command of the data source"] = async () => await source.ExecAsync(insert, Ct),
            ["a command of a connection"] = async () =>
            {
                await using var c = await source.OpenConnectionAsync(Ct);
                await using var cmd = new NpgsqlCommand(insert, c);
                await Assert.ThrowsAsync<ReadsOnlyWriteException>(() => cmd.ExecuteNonQueryAsync(Ct));
                await using var read = new NpgsqlCommand("select 7", c);                         // the same connection goes on
                Assert.Equal(7, await read.ExecuteScalarAsync(Ct));
                await cmd.ExecuteNonQueryAsync(Ct);
            },
            ["a synchronous command"] = () => { using var c = source.OpenConnection(); using var cmd = new NpgsqlCommand(insert, c); cmd.ExecuteNonQuery(); return Task.CompletedTask; },
            ["a batch"] = async () =>
            {
                await using var c = await source.OpenConnectionAsync(Ct);
                await using var batch = new NpgsqlBatch(c) { BatchCommands = { new NpgsqlBatchCommand("select 1"), new NpgsqlBatchCommand(insert) } };
                await batch.ExecuteNonQueryAsync(Ct);
            },
            ["a batch of the data source"] = async () =>
            {
                await using var batch = source.CreateBatch();
                batch.BatchCommands.Add(new NpgsqlBatchCommand(insert));
                await batch.ExecuteNonQueryAsync(Ct);
            },
            ["a prepared command"] = async () =>
            {
                await using var c = await source.OpenConnectionAsync(Ct);
                await using var cmd = new NpgsqlCommand(insert, c);
                await cmd.PrepareAsync(Ct);
                await cmd.ExecuteNonQueryAsync(Ct);
            },
            ["a transaction"] = async () =>
            {
                await using var c = await source.OpenConnectionAsync(Ct);
                await using var tx = await c.BeginTransactionAsync(Ct);
                await using var cmd = new NpgsqlCommand(insert, c, tx);
                try { await cmd.ExecuteNonQueryAsync(Ct); }
                finally { await tx.CommitAsync(Ct); }
            },
        };
        foreach (var (name, way) in ways)
        {
            for (var i = 0; i < 10; i++)
            {
                var error = await Record.ExceptionAsync(() => InReadsOnlyFlow(way));
                Assert.True(error is ReadsOnlyWriteException, $"{name}, round {i + 1}: {error?.GetType().Name ?? "nothing was thrown"} {error?.Message}");
            }
            Assert.Equal(0L, await source.ScalarAsync<long>("select count(*) from row_check", Ct));
            // both connections of the pool at once
            await using var one = await source.OpenConnectionAsync(Ct);
            await using var two = await source.OpenConnectionAsync(Ct);
            foreach (var c in new[] { one, two }) { await using var ok = new NpgsqlCommand("select 7", c); Assert.Equal(7, await ok.ExecuteScalarAsync(Ct)); }
        }

        // the history line of the service itself, and any flow that is not ReadsOnly, write as always
        await InReadsOnlyFlow(async () => { using (RequestDb.Audit()) await source.ExecAsync(insert, Ct); });
        await source.ExecAsync(insert, Ct);
        Assert.Equal(2L, await source.ScalarAsync<long>("select count(*) from row_check", Ct));
    }

    /// <summary>The watch lives in the async flow: what enters it here ends with this method.</summary>
    private static async Task InReadsOnlyFlow(Func<Task> work)
    {
        await Task.Yield();
        RequestDb.EnterReadsOnly();
        await work();
    }
}
