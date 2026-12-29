using Base.Data;
using Npgsql;

namespace Base.Tests;

/// <summary>A statement that fails at the very use that prepares it must not spoil the connection for the next one who asks the same (decision 1153), against a real PostgreSQL.</summary>
public class HalfPreparedTests
{
    private const string Sql = "select 10 / $1";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Good, failing (the use that prepares: dividing by zero fails while the server plans, as a cancelled one does), then good twice more. One connection, so all of them meet the same one.</summary>
    private static async Task ProbeAsync(Func<int, Task<List<int>>> ask)
    {
        Assert.Equal([10], await ask(1));
        Assert.Equal("22012", (await Assert.ThrowsAsync<PostgresException>(() => ask(0))).SqlState);
        Assert.Equal([5], await ask(2));
        Assert.Equal([2], await ask(5));
    }

    private static async Task<DataSources> SourcesAsync(TestDb db)
    {
        var pair = Database.CreatePair(new NpgsqlConnectionStringBuilder(db.ConnectionString) { MaxPoolSize = 1 }.ConnectionString);
        await pair.Read.ScalarAsync<int>("select 1", Ct);
        return pair;
    }

    [Fact]
    public async Task The_reads_of_the_next_request_work_after_one_failed_while_it_was_prepared()
    {
        await using var db = await TestDb.CreateAsync();
        await using var pair = await SourcesAsync(db);
        await ProbeAsync(async n =>
        {
            await using var scope = new SqlScope(pair.Read);
            return await scope.QueryAsync(Sql, static r => r.GetInt32(0), Ct, n);
        });
    }

    [Fact]
    public async Task The_same_request_may_go_on_reading_after_a_failed_statement()
    {
        await using var db = await TestDb.CreateAsync();
        await using var pair = await SourcesAsync(db);
        await using var scope = new SqlScope(pair.Read);
        await ProbeAsync(async n => await scope.QueryAsync(Sql, static r => r.GetInt32(0), Ct, n));
        Assert.Equal(1, scope.Opened);
    }

    [Fact]
    public async Task The_one_shot_helpers_work_after_a_failed_one()
    {
        await using var db = await TestDb.CreateAsync();
        await using var pair = await SourcesAsync(db);
        await ProbeAsync(n => pair.Read.QueryAsync(Sql, static r => r.GetInt32(0), Ct, n));
        await ProbeAsync(async n => [await pair.Read.ScalarAsync<int>("select 10  / $1", Ct, n)]);
        await ProbeAsync(async n => [int.Parse((await pair.Read.FirstAsync("select (10 / $1)::text", static r => r.GetString(0), Ct, n))!, System.Globalization.CultureInfo.InvariantCulture)]);
    }

    [Fact]
    public async Task A_read_somebody_gave_up_leaves_the_connection_usable()
    {
        await using var db = await TestDb.CreateAsync();
        await using var pair = await SourcesAsync(db);
        const string slow = "select pg_sleep($1)::text";
        await pair.Read.QueryAsync(slow, static r => r.GetString(0), Ct, 0.0);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        gone.CancelAfter(150);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pair.Read.QueryAsync(slow, static r => r.GetString(0), gone.Token, 20.0));
        Assert.Single(await pair.Read.QueryAsync(slow, static r => r.GetString(0), Ct, 0.0));
        Assert.Single(await pair.Read.QueryAsync(slow, static r => r.GetString(0), Ct, 0.0));
    }
}
