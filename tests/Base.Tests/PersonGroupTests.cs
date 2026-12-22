using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;

namespace Base.Tests;

/// <summary>An app with an administrator and people who have real sessions, and the services of the groups and shares run as they are (permission, transaction, the check of the session).</summary>
internal sealed class GroupWorld : IAsyncDisposable
{
    private GroupWorld(TestDb db)
    {
        Db = db;
        Accounts = new TestAccounts(db);
        Groups = new PersonGroupStore(Accounts.Clock, Accounts.Audit);
        Access = new SessionAccess(Accounts.Sessions, Accounts.Audit);
    }

    public TestDb Db { get; }
    public TestAccounts Accounts { get; }
    public PersonGroupStore Groups { get; }
    public OwnGroupDirectory Directory { get; } = new();
    private SessionAccess Access { get; }

    // member holds the permission of the people on purpose: a change of a group still asks for the role admin
    private static readonly Permissions Table = new(new Dictionary<string, string[]> { ["member"] = [BasePermissions.People], ["viewer"] = [] });

    public Caller Admin { get; private set; } = null!;
    public SessionIdentity AdminIdentity { get; private set; } = null!;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<GroupWorld> CreateAsync()
    {
        var db = await TestDb.CreateAsync();
        // the settings of the caller come from a table of the web module, which TestDb migrates too
        var w = new GroupWorld(db);
        var (_, token, _) = await w.Accounts.SetUpAsync("root");
        w.AdminIdentity = await w.Accounts.WhoAsync(token);
        w.Admin = TestAccounts.AsCaller(w.AdminIdentity);
        return w;
    }

    public async Task<Caller> PersonAsync(string name, string role = "member")
    {
        var made = await Accounts.Users.CreateAsync(name, "!", Totp.NewSecret(), confirmed: true, [], [role], replacePending: false, Ct);
        var token = await Accounts.Sessions.CreateAsync(made.Id, TestAccounts.Ip, "agent", Ct);
        return await Accounts.CallerAsync(token);
    }

    public async Task<Result<TOut>> RunAsync<TIn, TOut>(Caller who, Service<TIn, TOut> service, TIn input)
    {
        await using var scope = new RequestScope(new DataSources(Db.Data, Db.Data), Access, Access, Table);
        scope.UseCaller(who);
        return await scope.Run(service, input, Ct);
    }

    public async Task<T> OkAsync<TIn, T>(Caller who, Service<TIn, T> service, TIn input)
    {
        var done = await RunAsync(who, service, input);
        Assert.True(done.Ok, done.Error?.Code);
        return done.Value;
    }

    /// <summary>A group with these members, made by the administrator.</summary>
    public async Task<Guid> GroupAsync(string name, params Caller[] members)
    {
        var group = await OkAsync(Admin, new CreatePersonGroup(Groups), name);
        foreach (var m in members) await OkAsync(Admin, new AddGroupMember(Groups), new GroupMemberInput(group.Id, m.UserId));
        return group.Id;
    }

    public async Task<string[]> NamesSeenByAsync(Caller who) =>
        [.. (await OkAsync(who, new ListOwnPeople(Directory), new OwnPeopleQuery(Limit: 200))).Items.Select(p => p.Name)];

    public ValueTask DisposeAsync() => Db.DisposeAsync();
}

/// <summary>Groups of people and the directory of the own groups (decision 906).</summary>
public class PersonGroupTests
{
    private static CancellationToken Ct => GroupWorld.Ct;

    [Fact]
    public async Task A_non_administrator_cannot_change_groups_even_with_the_permission_of_the_people()
    {
        await using var w = await GroupWorld.CreateAsync();
        var anna = await w.PersonAsync("anna");
        var vera = await w.PersonAsync("vera", "viewer");
        var home = await w.GroupAsync("Home", anna);
        foreach (var who in new[] { anna, vera })
        {
            Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(who, new CreatePersonGroup(w.Groups), "Mine")).Error!.Kind);
            Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(who, new RenamePersonGroup(w.Groups), new RenamePersonGroupInput(home, "Mine"))).Error!.Kind);
            Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(who, new RemovePersonGroup(w.Groups), home)).Error!.Kind);
            Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(who, new AddGroupMember(w.Groups), new GroupMemberInput(home, vera.UserId))).Error!.Kind);
            Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(who, new RemoveGroupMember(w.Groups), new GroupMemberInput(home, anna.UserId))).Error!.Kind);
        }
        // and the store itself refuses a caller who is no administrator
        await using (var tx = await SqlTx.BeginAsync(w.Db.Data, Ct))
        {
            Assert.Equal(ErrorKind.Forbidden, (await w.Groups.CreateAsync(tx, anna, "Mine", null, Ct)).Error!.Kind);
            Assert.Equal(ErrorKind.Forbidden, (await w.Groups.AddMemberAsync(tx, anna, home, vera.UserId, null, Ct)).Error!.Kind);
        }
        Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from person_groups where name = 'Home'"));
        Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from person_group_members"));
    }

    [Fact]
    public async Task The_directory_names_only_the_active_people_of_the_own_groups_with_id_and_name_and_nothing_else()
    {
        await using var w = await GroupWorld.CreateAsync();
        var anna = await w.PersonAsync("anna");
        var ben = await w.PersonAsync("Ben");
        var carl = await w.PersonAsync("carl");
        var dora = await w.PersonAsync("dora");
        var emil = await w.PersonAsync("emil");
        var lone = await w.PersonAsync("lone");
        await w.GroupAsync("Home", anna, ben, emil);
        await w.GroupAsync("Other", carl, dora);
        await w.GroupAsync("Club", anna, ben);                      // two common groups: still one line

        Assert.Equal(["Ben", "emil"], await w.NamesSeenByAsync(anna));
        Assert.Equal(["dora"], await w.NamesSeenByAsync(carl));
        Assert.Empty(await w.NamesSeenByAsync(lone));
        Assert.Empty(await w.NamesSeenByAsync(w.Admin));            // the administrator is in no group and sees nobody here

        // a blocked person is not listed
        Assert.True((await w.Accounts.People.SetBlockedAsync(w.AdminIdentity, emil.UserId, true, TestAccounts.Ip, Ct)).Ok);
        Assert.Equal(["Ben"], await w.NamesSeenByAsync(anna));

        // id and display name, nothing else
        Assert.Equal(["Id", "Name"], typeof(OwnPerson).GetProperties().Select(p => p.Name).Order());

        // bounded and paged
        Assert.True((await w.Accounts.People.SetBlockedAsync(w.AdminIdentity, emil.UserId, false, TestAccounts.Ip, Ct)).Ok);
        var first = await w.OkAsync(anna, new ListOwnPeople(w.Directory), new OwnPeopleQuery(Limit: 1));
        Assert.Equal(ben.UserId, Assert.Single(first.Items).Id);
        Assert.NotNull(first.Next);
        var second = await w.OkAsync(anna, new ListOwnPeople(w.Directory), new OwnPeopleQuery(first.Next, 1));
        Assert.Equal(emil.UserId, Assert.Single(second.Items).Id);
        Assert.Null(second.Next);
    }

    [Fact]
    public async Task A_change_of_a_group_is_audited_by_ids_and_a_removed_person_or_group_takes_its_rows_along()
    {
        await using var w = await GroupWorld.CreateAsync();
        var anna = await w.PersonAsync("anna");
        var ben = await w.PersonAsync("ben");
        var home = await w.GroupAsync("Home", anna, ben);
        await w.OkAsync(w.Admin, new AddGroupMember(w.Groups), new GroupMemberInput(home, anna.UserId));       // a member already: nothing more
        await w.OkAsync(w.Admin, new RenamePersonGroup(w.Groups), new RenamePersonGroupInput(home, "House"));
        Assert.Equal("House", Assert.Single(await w.OkAsync(anna, new ReadPersonGroups(w.Groups), new PersonGroupsQuery())).Name);
        Assert.Equal("House", Assert.Single(await w.OkAsync(w.Admin, new ReadPersonGroups(w.Groups), new PersonGroupsQuery(anna.UserId))).Name);
        Assert.Equal(ErrorKind.Forbidden, (await w.RunAsync(ben, new ReadPersonGroups(w.Groups), new PersonGroupsQuery(anna.UserId))).Error!.Kind);
        Assert.Equal("group.unknown", (await w.RunAsync(w.Admin, new AddGroupMember(w.Groups), new GroupMemberInput(Guid.NewGuid(), anna.UserId))).Error!.Code);
        Assert.Equal("people.unknown", (await w.RunAsync(w.Admin, new AddGroupMember(w.Groups), new GroupMemberInput(home, Guid.NewGuid()))).Error!.Code);
        Assert.Equal(ErrorKind.Invalid, (await w.RunAsync(w.Admin, new CreatePersonGroup(w.Groups), "  ")).Error!.Kind);

        var lines = await w.Db.Data.QueryAsync("select event, detail, user_name from account_audit where event like 'group.%' order by id", r => (Event: r.GetString(0), Detail: r.GetString(1), Who: r.GetString(2)), Ct);
        Assert.Equal(["group.create", "group.member.add", "group.member.add", "group.rename"], lines.Select(l => l.Event));
        Assert.All(lines, l => Assert.Equal("root", l.Who));
        Assert.Equal($"group={home:N} person={anna.UserId:N}", lines[1].Detail);
        Assert.Equal($"group={home:N}", lines[3].Detail);

        // a person who is deleted takes their memberships along
        Assert.True((await w.Accounts.People.DeleteAsync(w.Admin, ben.UserId, TestAccounts.Ip, Ct)).Ok);
        Assert.Equal(1, await w.Db.ScalarAsync<long>("select count(*) from person_group_members"));
        // and a removed group takes them too
        await w.OkAsync(w.Admin, new RemovePersonGroup(w.Groups), home);
        Assert.Equal(0, await w.Db.ScalarAsync<long>("select count(*) from person_group_members"));
        Assert.Empty(await w.OkAsync(anna, new ReadPersonGroups(w.Groups), new PersonGroupsQuery()));
    }
}
