using System.Net;
using Base.Accounts;
using Base.Data;
using Base.Service;

namespace Base.Tests;

/// <summary>The box "Also end all keys" of a new password and of "Sign out all others" (AUTH-10). Throwaway values only.</summary>
public class EndAllKeysTests
{
    private const string Box = "name=\"keys\"", Says = "AI apps and programs that use one of your keys are shut out until you give them a new one.";
    private const string NewPassword = "another good password";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task KeyAsync(TestDb db, Guid person)
    {
        await using var tx = await SqlTx.BeginAsync(db.Data, Ct);
        Assert.NotNull(await new AccessTokenStore(db.Data).CreateAsync(tx, person, person, "the AI app", 365, false, DateTimeOffset.UtcNow, Ct));
        await tx.CommitAsync(Ct);
    }

    private static Task<long> LiveAsync(TestDb db, Guid person) => db.ScalarAsync<long>("select count(*) from access_tokens where user_id = $1 and revoked_at is null", person);

    private static async Task<(TestDb Db, StartAppKit Kit, RealPerson Anna)> StartAsync()
    {
        var db = await TestDb.CreateAsync(migrate: false);
        var kit = await StartAppKit.StartAsync(db);
        return (db, kit, await kit.AddRealPersonAsync("anna", "member"));
    }

    [Theory]
    [InlineData("/account/password")]
    [InlineData("/account/devices/end-others")]
    public async Task The_box_is_there_and_ticked_only_for_a_person_who_has_such_a_key(string url)
    {
        var (db, kit, anna) = await StartAsync();
        await using var _db = db; await using var _kit = kit;
        var without = await kit.VisitAsync(url, anna.Who);
        Assert.Equal(HttpStatusCode.OK, without.Response.StatusCode);
        Assert.DoesNotContain(Box, without.Html);

        await KeyAsync(db, anna.Who.Id);
        var with = await kit.VisitAsync(url, anna.Who);
        Assert.Matches("<input[^>]*name=\"keys\"[^>]*checked", with.Html);
        Assert.Contains(Says, StartAppKit.Plain(with.Html));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_password_ends_the_tool_keys_too_when_the_box_stays_ticked_and_leaves_them_when_it_is_not(bool ticked)
    {
        var (db, kit, anna) = await StartAsync();
        await using var _db = db; await using var _kit = kit;
        await KeyAsync(db, anna.Who.Id);

        var fields = new List<(string, string)> { ("current", TestAccounts.Password), ("next", NewPassword) };
        if (ticked) fields.Add(("keys", "1"));
        var (response, _) = await kit.SendFormAsync("/account/password", anna.Who, [.. fields]);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal(ticked ? 0 : 1, await LiveAsync(db, anna.Who.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Signing_out_the_others_ends_the_tool_keys_too_only_with_the_tick(bool ticked)
    {
        var (db, kit, anna) = await StartAsync();
        await using var _db = db; await using var _kit = kit;
        await KeyAsync(db, anna.Who.Id);
        var other = await kit.AddDeviceAsync(anna.Who.Id);

        var (response, html) = await kit.SendFormAsync("/account/devices/end-others", anna.Who, ticked ? [("keys", "1")] : []);
        if (StartAppKit.IsReally(response, html)) Assert.Fail("the step asked again: the test sends no confirmation");

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sessions where user_id = $1", anna.Who.Id));
        Assert.Equal(ticked ? 0 : 1, await LiveAsync(db, anna.Who.Id));
    }
}
