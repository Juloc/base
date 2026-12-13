using System.Net;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The hook of an app when a person is deleted (<see cref="IPersonDeleting"/>, Files decision 66): the delete dialog shows its choices as a group of tiles, a key it did not offer is refused (400) before anything is deleted, and it is called ONCE with the chosen key after the delete
/// committed, never when the delete failed. No hook: the dialog is as it was. Through the start app with a throwaway database.
/// </summary>
public sealed class PersonDeletingTests
{
    private sealed class Hook(Func<Guid, Task>? seen = null) : IPersonDeleting
    {
        public List<(Guid Person, string Key)> Called { get; } = [];
        public IReadOnlyList<PersonDeleteChoice> Choices(Guid personId) => [new("keep", "people.block"), new("delete", "people.delete", IsDefault: true)];
        public async Task OnDeletedAsync(Guid personId, string chosenKey, CancellationToken ct)
        {
            Called.Add((personId, chosenKey));
            if (seen is not null) await seen(personId);
        }
    }

    private static async Task<(StartAppKit Kit, RealPerson Admin)> StartAsync(TestDb db, params IPersonDeleting[] hooks)
    {
        var kit = await StartAppKit.StartAsync(db, configure: b => { foreach (var h in hooks) b.Services.AddSingleton(h); });
        return (kit, await kit.AddRealPersonAsync("root", "admin"));
    }

    private static Task<long> RowsAsync(TestDb db, Guid person) => db.ScalarAsync<long>("select count(*) from users where id = $1", person);

    [Fact]
    public async Task The_dialog_shows_the_choices_of_each_hook_as_a_group_of_tiles_and_no_hook_leaves_it_as_it_was()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var hook = new Hook();
        var (kit, admin) = await StartAsync(db, hook);
        await using var _ = kit;
        var mia = await kit.AddPersonAsync("mia", "member");
        var html = (await kit.VisitAsync($"/people/{mia.Id}/delete", admin.Who)).Html;
        Assert.Contains("name=\"choice0\" value=\"keep\"", html);
        Assert.Contains("name=\"choice0\" value=\"delete\" checked", html);          // the default is set
        Assert.Contains("name=\"_confirms\" value=\"people.delete\"", html);          // still the step's own confirmation
        Assert.Empty(hook.Called);                                                  // a visit changes nothing

        await using var db2 = await TestDb.CreateAsync(migrate: false);
        var (plain, admin2) = await StartAsync(db2);
        await using var __ = plain;
        var ann = await plain.AddPersonAsync("ann", "member");
        var bare = (await plain.VisitAsync($"/people/{ann.Id}/delete", admin2.Who)).Html;
        Assert.DoesNotContain("name=\"choice0\"", bare);
        Assert.Contains("name=\"_confirms\" value=\"people.delete\"", bare);
        Assert.Equal("/people", StartAppKit.Location((await plain.SendFormAsync($"/people/{ann.Id}/delete", admin2.Who)).Response));          // and deletes as before
        Assert.Equal(0L, await RowsAsync(db2, ann.Id));
    }

    [Fact]
    public async Task A_key_the_hook_did_not_offer_is_refused_before_anything_is_deleted()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var hook = new Hook();
        var (kit, admin) = await StartAsync(db, hook);
        await using var _ = kit;
        var mia = await kit.AddPersonAsync("mia", "member");

        var page = await kit.SendFormAsync($"/people/{mia.Id}/delete", admin.Who, ("choice0", "burn"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, page.Response.StatusCode);          // a form that is not valid, as every other page answers it
        Assert.Equal(1L, await RowsAsync(db, mia.Id));
        Assert.Empty(hook.Called);

        // the service itself says 400 (and a second field, which no hook asked, is refused too)
        var ct = TestContext.Current.CancellationToken;
        var delete = kit.App.Services.GetRequiredService<DeletePerson>();
        var scope = new RequestScope(kit.App.Services.GetRequiredService<DataSources>(), kit.App.Services.GetRequiredService<ICallerReader>(), kit.App.Services.GetRequiredService<ISessionGate>(), kit.App.Services.GetRequiredService<Permissions>(), kit.Accounts.Clock);
        await using (scope)
        {
            await scope.ResolveCallerAsync(admin.Token, ct);
            var unknown = await scope.Run(delete, new DeletePersonInput(mia.Id, ["burn"]), ct);
            Assert.Equal(400, (int)unknown.Error!.Kind);
            Assert.Equal("choice0", Assert.Single(unknown.Error.Fields!).Key);
            var extra = await scope.Run(delete, new DeletePersonInput(mia.Id, ["keep", "keep"]), ct);
            Assert.Equal(400, (int)extra.Error!.Kind);
        }
        Assert.Equal(1L, await RowsAsync(db, mia.Id));
        Assert.Empty(hook.Called);
    }

    [Fact]
    public async Task The_hook_is_called_once_with_the_chosen_key_after_the_delete_committed_and_gets_the_default_when_nothing_was_chosen()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var gone = new List<long>();
        var hook = new Hook(async person => gone.Add(await db.ScalarAsync<long>("select count(*) from users where id = $1", person)));
        var (kit, admin) = await StartAsync(db, hook);
        await using var _ = kit;
        var mia = await kit.AddPersonAsync("mia", "member");
        var ann = await kit.AddPersonAsync("ann", "member");

        Assert.Equal(HttpStatusCode.SeeOther, (await kit.SendFormAsync($"/people/{mia.Id}/delete", admin.Who, ("choice0", "keep"))).Response.StatusCode);
        Assert.Equal([(mia.Id, "keep")], hook.Called);
        Assert.Equal([0L], gone);                                                    // the row was already gone: the hook ran after the commit
        Assert.Equal(HttpStatusCode.SeeOther, (await kit.SendFormAsync($"/people/{ann.Id}/delete", admin.Who)).Response.StatusCode);
        Assert.Equal([(mia.Id, "keep"), (ann.Id, "delete")], hook.Called);          // nothing chosen: the default, once more for the other person only
    }

    [Fact]
    public async Task The_hook_is_not_called_when_the_delete_fails()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var hook = new Hook();
        var (kit, admin) = await StartAsync(db, hook);
        await using var _ = kit;
        // nobody deletes themselves (and the last administrator stays): the delete is refused, so nobody is told it happened
        var own = await kit.SendFormAsync($"/people/{admin.Id}/delete", admin.Who, ("choice0", "delete"));
        Assert.Contains("You cannot do this to yourself.", StartAppKit.Plain(own.Html));
        Assert.Equal(1L, await RowsAsync(db, admin.Id));
        Assert.Empty(hook.Called);
        // a person who does not exist
        var none = await kit.SendFormAsync($"/people/{Guid.NewGuid()}/delete", admin.Who, ("choice0", "delete"));
        Assert.NotEqual(HttpStatusCode.SeeOther, none.Response.StatusCode);
        Assert.Empty(hook.Called);
    }
}
