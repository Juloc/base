using Base.Accounts;
using Base.Data;

namespace Base.Tests;

/// <summary>The one condition "this person's access holds" (AUTH-14): active AND not ended by the hub, asked by every statement that reaches a person.</summary>
public class PersonAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Old = "old password from the other system";

    [Fact]
    public async Task The_helper_holds_for_an_active_person_only_and_for_nobody_the_hub_ended()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var made = (await a.Import.ImportAsync("ada", TestAccounts.LegacyHash(Old), "member", false)).Value;
        await db.ExecAsync("create table things (user_id uuid not null)");
        await db.ExecAsync("insert into things values ($1)", made);
        async Task<(long Alias, long Column, long Parameter)> CountAsync() => (
            await db.ScalarAsync<long>($"select count(*) from users u where {PersonAccess.Holds("u")}"),
            await db.ScalarAsync<long>($"select count(*) from things where {PersonAccess.HoldsFor("things.user_id")}"),
            await db.ScalarAsync<long>($"select count(*) where {PersonAccess.HoldsFor("$1")}", made));

        Assert.Equal((1L, 1L, 1L), await CountAsync());
        await db.ExecAsync("update users set hub_ended_at = now()");
        Assert.Equal((0L, 0L, 0L), await CountAsync());
        await db.ExecAsync("update users set hub_ended_at = null, state = 'blocked'");
        Assert.Equal((0L, 0L, 0L), await CountAsync());
    }

    [Theory]
    [InlineData("user_id")]          // alone it would mean a column of users inside the condition, and hold for everybody
    [InlineData("id")]
    [InlineData("t.id or true")]
    public void A_column_without_its_table_is_refused(string column) => Assert.Throws<ArgumentException>(() => PersonAccess.HoldsFor(column));

    [Fact]
    public async Task A_person_the_hub_ended_takes_no_step_of_an_imported_sign_in()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        var id = (await a.Import.ImportAsync("ada", TestAccounts.LegacyHash(Old), "member", false)).Value;
        await db.ExecAsync("update users set hub_ended_at = now() where id = $1", id);

        Assert.False(await a.Users.SetUpImportedAsync(id, Totp.NewSecret(), ["a"], Ct));
        Assert.False(await a.Users.ConfirmImportedAsync(id, 1, Ct));
        Assert.False(await a.Users.ConfirmImportedPasswordOnlyAsync(id, Ct));
        Assert.True(await db.ScalarAsync<bool>("select imported and not totp_confirmed from users where id = $1", id));
    }

    [Fact]
    public async Task The_authenticator_of_a_person_the_hub_ended_is_not_taken_away()
    {
        await using var db = await TestDb.CreateAsync();
        var a = new TestAccounts(db);
        await a.Users.CreateAsync("ben", await a.HashAsync(TestAccounts.Password), Totp.NewSecret(), confirmed: true, [], ["member"], replacePending: false);
        var id = await db.ScalarAsync<Guid>("select id from users where name = 'ben'");
        await db.ExecAsync("update users set hub_ended_at = now() where id = $1", id);

        Assert.False(await a.Users.RemoveTotpAsync(id, null, Ct));
        Assert.False(await db.ScalarAsync<bool>("select no_totp from users where id = $1", id));
    }
}
