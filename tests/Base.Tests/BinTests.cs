using System.Net;
using Base.Data;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Base.Tests;

/// <summary>
/// The bin (decision 484, P4): what the Undo of the toast may restore (only the person's own entry, only within 30 days) and what the housekeeping removes (only what is older than 30 days).
/// </summary>
public class BinTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> PostAsync(StartAppKit kit, string url, TestPerson who) =>
        await kit.Client.SendAsync(kit.Post(url, who, who.FormToken, []), Ct);

    private static async Task<Guid> ItemAsync(TestDb db, Guid user, string title)
    {
        var id = Guid.NewGuid();
        await db.ExecAsync("insert into sk_items (id, user_id, title) values ($1, $2, $3)", id, user, title);
        return id;
    }

    [Fact]
    public async Task The_undo_restores_only_the_persons_own_entry_and_only_within_thirty_days()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var ben = await kit.AddPersonAsync("Test Ben", "member", "en");
        var mine = await ItemAsync(db, ann.Id, "Mine");

        // deleting is the bin, with the toast's Undo and no question
        var gone = await PostAsync(kit, $"/items/{mine}/trash", ann);
        Assert.Equal(HttpStatusCode.SeeOther, gone.StatusCode);
        Assert.Contains("hint.item_trashed", string.Join(';', gone.Headers.GetValues("Set-Cookie")).Replace("%7C", "|"));
        Assert.Contains($"/items/{mine}/undo", Uri.UnescapeDataString(string.Join(';', gone.Headers.GetValues("Set-Cookie"))));
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from sk_items where id = $1 and deleted_at is not null", mine));
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.SendAsync(kit.Get($"/items/{mine}", ann.Token), Ct)).StatusCode);   // a deleted entry is not read

        // another person's undo changes nothing and is 404 (DATA-03)
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(kit, $"/items/{mine}/undo", ben)).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from sk_items where id = $1 and deleted_at is not null", mine));

        // after 30 days the Undo no longer works
        await db.ExecAsync("update sk_items set deleted_at = now() - interval '31 days' where id = $1", mine);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(kit, $"/items/{mine}/undo", ann)).StatusCode);

        // within 30 days it does
        await db.ExecAsync("update sk_items set deleted_at = now() - interval '29 days' where id = $1", mine);
        Assert.Equal(HttpStatusCode.SeeOther, (await PostAsync(kit, $"/items/{mine}/undo", ann)).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("select count(*) from sk_items where id = $1 and deleted_at is null", mine));
        // a live entry has nothing to restore
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(kit, $"/items/{mine}/undo", ann)).StatusCode);
    }

    [Fact]
    public async Task The_housekeeping_removes_only_rows_that_went_into_the_bin_more_than_thirty_days_ago()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var live = await ItemAsync(db, ann.Id, "Live");
        var fresh = await ItemAsync(db, ann.Id, "Fresh");
        var old = await ItemAsync(db, ann.Id, "Old");
        await db.ExecAsync("update sk_items set deleted_at = now() - interval '29 days' where id = $1", fresh);
        await db.ExecAsync("update sk_items set deleted_at = now() - interval '31 days' where id = $1", old);

        var worker = kit.App.Services.GetServices<IHostedService>().OfType<BinPurgeWorker>().Single();
        Assert.Equal(1, await worker.RunOnceAsync(Ct));
        Assert.Equal(2L, await db.ScalarAsync<long>("select count(*) from sk_items where id = any($1)", new[] { live, fresh }));
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from sk_items where id = $1", old));
    }

    [Theory]
    [InlineData("items; drop table users")]
    [InlineData("Items")]
    [InlineData("")]
    [InlineData("1items")]
    public async Task A_table_name_with_anything_but_lower_case_letters_digits_and_underscores_is_refused(string table)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Bin.PurgeAsync(null!, table, DateTimeOffset.UtcNow, Ct));
    }
}
