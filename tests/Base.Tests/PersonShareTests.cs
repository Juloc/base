using Base.Accounts;
using Base.Core;
using Base.Data;

namespace Base.Tests;

/// <summary>One thing shared with one person of an own group (decision 907). The app's table of things is a stand-in: an id and its owner.</summary>
public class PersonShareTests
{
    private static CancellationToken Ct => GroupWorld.Ct;

    /// <summary>anna and ben in one group, carl in another; anna has two lists and a note.</summary>
    private sealed class World : IAsyncDisposable
    {
        public required GroupWorld W { get; init; }
        public PersonShareStore Shares { get; private set; } = null!;
        public Base.Service.Caller Anna { get; private set; } = null!;
        public Base.Service.Caller Ben { get; private set; } = null!;
        public Base.Service.Caller Carl { get; private set; } = null!;
        public Guid Home { get; private set; }

        public static async Task<World> CreateAsync()
        {
            var w = new World { W = await GroupWorld.CreateAsync() };
            w.Shares = new PersonShareStore(w.W.Accounts.Clock);
            w.Anna = await w.W.PersonAsync("anna");
            w.Ben = await w.W.PersonAsync("ben");
            w.Carl = await w.W.PersonAsync("carl");
            w.Home = await w.W.GroupAsync("Home", w.Anna, w.Ben);
            await w.W.GroupAsync("Other", w.Carl);
            await w.W.Db.ExecAsync("create table things (kind text, id text, user_id uuid)");
            await w.W.Db.ExecAsync("insert into things values ('list', 'x', $1), ('list', 'y', $1), ('note', 'x', $1)", w.Anna.UserId);
            return w;
        }

        public Task<Result<Base.Service.None>> ShareAsync(Base.Service.Caller from, Guid to, string item = "x", bool write = false, string kind = "list") =>
            W.RunAsync(from, new ShareThing(Shares), new ShareThingInput(to, kind, item, write));

        /// <summary>The app's own list query of one kind: its rows that are the person's or shared with them, by the set-based SQL form.</summary>
        public async Task<string[]> ListOfAsync(Base.Service.Caller who, string kind = "list") =>
            [.. await W.Db.Data.QueryAsync("""
                select t.id from things t
                left join person_shared_with($1, $2) s on s.owner_id = t.user_id and s.item = t.id
                where t.kind = $2 and (t.user_id = $1 or s.owner_id is not null) order by t.id
                """, r => r.GetString(0), Ct, who.UserId, kind)];

        public async Task<(bool Read, bool Write)> MayAsync(Base.Service.Caller who, Base.Service.Caller owner, string item = "x", string kind = "list")
        {
            await using var sql = new SqlScope(W.Db.Data);
            return (await Shares.MayReadAsync(sql, who.UserId, owner.UserId, kind, item, Ct), await Shares.MayWriteAsync(sql, who.UserId, owner.UserId, kind, item, Ct));
        }

        public async Task<IReadOnlyList<SharedWithMe>> WithAsync(Base.Service.Caller who) => (await W.OkAsync(who, new ListSharedWithMe(Shares), new SharedWithMeQuery())).Items;

        /// <summary>Ben reaches nothing of Anna by any of the three ways.</summary>
        public async Task NothingForBenAsync()
        {
            Assert.Equal((false, false), await MayAsync(Ben, Anna));
            Assert.Empty(await WithAsync(Ben));
            Assert.Empty(await ListOfAsync(Ben));
        }

        public ValueTask DisposeAsync() => W.DisposeAsync();
    }

    [Fact]
    public async Task A_person_outside_the_own_groups_cannot_be_shared_with_and_is_refused_exactly_like_an_unknown_id()
    {
        await using var w = await World.CreateAsync();
        var unknown = (await w.ShareAsync(w.Anna, Guid.NewGuid())).Error!;
        Assert.Equal("people.unknown", unknown.Code);
        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.Carl.UserId)).Error);          // outside the own groups
        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.Anna.UserId)).Error);          // herself
        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.W.Admin.UserId)).Error);       // the administrator is in no group of hers
        Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, w.Ben.UserId, true, TestAccounts.Ip, Ct)).Ok);
        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.Ben.UserId)).Error);           // blocked
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log"));

        foreach (var (kind, item) in new[] { ("", "x"), ("List", "x"), ("list", ""), ("list", " x"), (new string('k', 41), "x"), ("list", new string('i', 201)) })
            Assert.Equal(ErrorKind.Invalid, (await w.ShareAsync(w.Anna, w.Ben.UserId, item, kind: kind)).Error!.Kind);
    }

    [Fact]
    public async Task A_person_the_hub_took_the_access_from_is_in_no_own_group_until_they_are_let_in_again()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId)).Ok);

        await w.W.Db.ExecAsync("update users set hub_ended_at = now() where id = $1", w.Ben.UserId);          // as AccessEnding marks them: the state stays 'active'
        await w.NothingForBenAsync();
        Assert.Equal("people.unknown", (await w.ShareAsync(w.Anna, w.Ben.UserId, "y")).Error!.Code);

        await w.W.Db.ExecAsync("update users set hub_ended_at = null where id = $1", w.Ben.UserId);
        Assert.Equal((true, false), await w.MayAsync(w.Ben, w.Anna));
    }

    [Fact]
    public async Task The_receiver_sees_the_shared_thing_and_nothing_else_of_the_owner()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId)).Ok);

        Assert.Equal((true, false), await w.MayAsync(w.Ben, w.Anna));
        Assert.Equal((false, false), await w.MayAsync(w.Ben, w.Anna, "y"));
        Assert.Equal((false, false), await w.MayAsync(w.Ben, w.Anna, "x", "note"));
        Assert.Equal((false, false), await w.MayAsync(w.Carl, w.Anna));
        Assert.Equal((true, true), await w.MayAsync(w.Anna, w.Anna, "y"));                   // the own thing
        Assert.Equal(["x"], await w.ListOfAsync(w.Ben));
        Assert.Empty(await w.ListOfAsync(w.Ben, "note"));
        Assert.Empty(await w.ListOfAsync(w.Carl));

        var seen = Assert.Single(await w.WithAsync(w.Ben));
        Assert.Equal((w.Anna.UserId, "anna", "list", "x", false), (seen.Owner, seen.OwnerName, seen.Kind, seen.Item, seen.MayWrite));
        Assert.Empty(await w.WithAsync(w.Carl));
        Assert.Empty((await w.W.OkAsync(w.Ben, new ListMyShares(w.Shares), new MySharesQuery())).Items);
        var mine = Assert.Single((await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery())).Items);
        Assert.Equal((w.Ben.UserId, "ben", "list", "x"), (mine.Person, mine.PersonName, mine.Kind, mine.Item));
    }

    [Fact]
    public async Task A_read_only_share_cannot_write_and_every_change_of_a_share_is_one_line_of_the_log()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId)).Ok);
        Assert.Equal((true, false), await w.MayAsync(w.Ben, w.Anna));
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId)).Ok);                          // already so: no line
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);
        Assert.Equal((true, true), await w.MayAsync(w.Ben, w.Anna));
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: false)).Ok);
        Assert.Equal((true, false), await w.MayAsync(w.Ben, w.Anna));
        await w.W.OkAsync(w.Anna, new UnshareThing(w.Shares), new UnshareThingInput(w.Ben.UserId, "list", "x"));
        await w.W.OkAsync(w.Anna, new UnshareThing(w.Shares), new UnshareThingInput(w.Ben.UserId, "list", "x"));       // nothing left: no line

        var log = await w.W.Db.Data.QueryAsync("select action, may_write, created_by from person_share_log order by id", r => (r.GetString(0), r.GetBoolean(1), r.GetGuid(2)), Ct);
        Assert.Equal([("on", false, w.Anna.UserId), ("on", true, w.Anna.UserId), ("on", false, w.Anna.UserId), ("off", false, w.Anna.UserId)], log);
    }

    [Fact]
    public async Task Unsharing_leaving_the_group_removing_it_and_blocking_either_person_each_end_the_access_at_once()
    {
        await using var w = await World.CreateAsync();
        var groups = w.W.Groups;
        async Task SharedAsync()
        {
            Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);
            Assert.Equal((true, true), await w.MayAsync(w.Ben, w.Anna));
            Assert.Equal(["x"], await w.ListOfAsync(w.Ben));
        }

        await SharedAsync();
        await w.W.OkAsync(w.Anna, new UnshareThing(w.Shares), new UnshareThingInput(w.Ben.UserId, "list", "x"));
        await w.NothingForBenAsync();

        // a second common group keeps the access; leaving the last one ends it
        await SharedAsync();
        var club = await w.W.GroupAsync("Club", w.Anna, w.Ben);
        await w.W.OkAsync(w.W.Admin, new RemoveGroupMember(groups), new GroupMemberInput(w.Home, w.Ben.UserId));
        Assert.Equal((true, true), await w.MayAsync(w.Ben, w.Anna));
        await w.W.OkAsync(w.W.Admin, new RemoveGroupMember(groups), new GroupMemberInput(club, w.Ben.UserId));
        await w.NothingForBenAsync();
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));

        await w.W.OkAsync(w.W.Admin, new AddGroupMember(groups), new GroupMemberInput(w.Home, w.Ben.UserId));
        await SharedAsync();
        await w.W.OkAsync(w.W.Admin, new RemovePersonGroup(groups), w.Home);
        await w.W.OkAsync(w.W.Admin, new RemovePersonGroup(groups), club);
        await w.NothingForBenAsync();

        await w.W.GroupAsync("Again", w.Anna, w.Ben);
        await SharedAsync();
        foreach (var blocked in new[] { w.Ben, w.Anna })
        {
            Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, blocked.UserId, true, TestAccounts.Ip, Ct)).Ok);
            await w.NothingForBenAsync();
            // the share only sleeps: the memberships are kept; the owner sees it without a name while it gives nothing
            var asleep = Assert.Single((await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery())).Items);
            Assert.Null(asleep.PersonName);
            Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, blocked.UserId, false, TestAccounts.Ip, Ct)).Ok);
            Assert.Equal((true, true), await w.MayAsync(w.Ben, w.Anna));
        }
    }

    [Fact]
    public async Task The_check_itself_asks_for_a_common_group_whatever_rows_are_there()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);
        await w.W.Db.ExecAsync("delete from person_group_members where user_id = $1", w.Ben.UserId);       // past the store: no share is deleted
        Assert.Equal(1, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
        await w.NothingForBenAsync();
    }

    [Fact]
    public async Task A_share_of_two_who_lose_their_last_common_group_is_gone_for_good_in_both_directions()
    {
        await using var w = await World.CreateAsync();
        var groups = w.W.Groups;
        await w.W.Db.ExecAsync("insert into things values ('list', 'z', $1)", w.Ben.UserId);
        async Task BothShareAsync()
        {
            Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);
            Assert.True((await w.ShareAsync(w.Ben, w.Anna.UserId, "z")).Ok);
        }
        async Task NothingAfterMeetingAgainAsync(string name)
        {
            await w.W.GroupAsync(name, w.Anna, w.Ben);
            Assert.Equal((false, false), await w.MayAsync(w.Ben, w.Anna));
            Assert.Equal((false, false), await w.MayAsync(w.Anna, w.Ben, "z"));
            Assert.Equal(["z"], await w.ListOfAsync(w.Ben));                 // only each one's own things
            Assert.Equal(["x", "y"], await w.ListOfAsync(w.Anna));
            Assert.Empty(await w.WithAsync(w.Ben));
            Assert.Empty(await w.WithAsync(w.Anna));
            Assert.Empty((await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery())).Items);
        }

        await BothShareAsync();
        await w.W.OkAsync(w.W.Admin, new RemoveGroupMember(groups), new GroupMemberInput(w.Home, w.Ben.UserId));
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
        var off = await w.W.Db.Data.QueryAsync("select owner_id, person_id, created_by from person_share_log where action = 'off'", r => (r.GetGuid(0), r.GetGuid(1), r.GetGuid(2)), Ct);
        Assert.Equal(2, off.Count);
        Assert.Contains((w.Anna.UserId, w.Ben.UserId, w.W.Admin.UserId), off);
        Assert.Contains((w.Ben.UserId, w.Anna.UserId, w.W.Admin.UserId), off);
        await NothingAfterMeetingAgainAsync("Club");

        // the removal of a group does the same; a blocked person loses the share too, because their membership goes
        await BothShareAsync();
        Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, w.Ben.UserId, true, TestAccounts.Ip, Ct)).Ok);
        var club = await w.W.Db.ScalarAsync<Guid>("select id from person_groups where name = 'Club'");
        await w.W.OkAsync(w.W.Admin, new RemovePersonGroup(groups), club);
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
        Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, w.Ben.UserId, false, TestAccounts.Ip, Ct)).Ok);
        await NothingAfterMeetingAgainAsync("Later");
        Assert.Equal(4, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log where action = 'off'"));
    }

    [Fact]
    public async Task Memberships_that_change_at_the_same_moment_leave_no_share_behind()
    {
        await using var w = await World.CreateAsync();
        var groups = w.W.Groups;
        var club = await w.W.GroupAsync("Club", w.Anna, w.Ben);
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId)).Ok);

        // two removals at once: the second waits, then sees that the first took the other common group away
        await using (var first = await SqlTx.BeginAsync(w.W.Db.Data, Ct))
        {
            Assert.True((await groups.RemoveMemberAsync(first, w.W.Admin, w.Home, w.Ben.UserId, null, Ct)).Ok);
            var second = w.W.RunAsync(w.W.Admin, new RemoveGroupMember(groups), new GroupMemberInput(club, w.Ben.UserId));
            await Task.Delay(500, Ct);
            Assert.False(second.IsCompleted);
            await first.CommitAsync(Ct);
            Assert.True((await second).Ok);
        }
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));

        // a share made while the removal is not committed yet waits for it and is refused
        await w.W.OkAsync(w.W.Admin, new AddGroupMember(groups), new GroupMemberInput(w.Home, w.Ben.UserId));
        await using (var removal = await SqlTx.BeginAsync(w.W.Db.Data, Ct))
        {
            Assert.True((await groups.RemoveMemberAsync(removal, w.W.Admin, w.Home, w.Ben.UserId, null, Ct)).Ok);
            var share = w.ShareAsync(w.Anna, w.Ben.UserId);
            await Task.Delay(500, Ct);
            Assert.False(share.IsCompleted);
            await removal.CommitAsync(Ct);
            Assert.Equal("people.unknown", (await share).Error!.Code);
        }
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
    }

    [Fact]
    public async Task Ending_the_shares_of_a_deleted_thing_leaves_nobody_with_it_not_even_under_the_same_item_again()
    {
        await using var w = await World.CreateAsync();
        var emil = await w.W.PersonAsync("emil");
        await w.W.OkAsync(w.W.Admin, new AddGroupMember(w.W.Groups), new GroupMemberInput(w.Home, emil.UserId));
        foreach (var to in new[] { w.Ben, emil })
        {
            Assert.True((await w.ShareAsync(w.Anna, to.UserId, write: true)).Ok);
            Assert.True((await w.ShareAsync(w.Anna, to.UserId, "y")).Ok);
            Assert.True((await w.ShareAsync(w.Anna, to.UserId, kind: "note")).Ok);
        }
        // another person's call on the same words ends nothing of anna's
        Assert.Equal(0, await w.W.OkAsync(w.Ben, new UnshareThingForAll(w.Shares), new SharedThingInput("list", "x")));

        Assert.Equal(2, await w.W.OkAsync(w.Anna, new UnshareThingForAll(w.Shares), new SharedThingInput("list", "x")));
        await w.W.Db.ExecAsync("delete from things where kind = 'list' and id = 'x'");
        await w.W.Db.ExecAsync("insert into things values ('list', 'x', $1)", w.Anna.UserId);
        foreach (var who in new[] { w.Ben, emil })
        {
            Assert.Equal((false, false), await w.MayAsync(who, w.Anna));
            Assert.Equal(["y"], await w.ListOfAsync(who));
            Assert.Equal(["x"], await w.ListOfAsync(who, "note"));
        }
        Assert.Equal(2, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log where action = 'off' and kind = 'list' and item = 'x'"));
    }

    [Fact]
    public async Task An_owner_may_lower_a_share_to_read_while_the_other_person_is_blocked_and_nothing_else()
    {
        await using var w = await World.CreateAsync();
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);
        Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, w.Ben.UserId, true, TestAccounts.Ip, Ct)).Ok);
        var unknown = (await w.ShareAsync(w.Anna, Guid.NewGuid())).Error!;

        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.Ben.UserId, "y")).Error);          // a new share stays refused
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: false)).Ok);
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: false)).Ok);              // already so: no line
        Assert.Equal(unknown, (await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Error);  // and writing is not given back
        Assert.Equal(1, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares where not may_write"));
        Assert.Equal(2, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log"));

        Assert.True((await w.W.Accounts.People.SetBlockedAsync(w.W.AdminIdentity, w.Ben.UserId, false, TestAccounts.Ip, Ct)).Ok);
        Assert.Equal((true, false), await w.MayAsync(w.Ben, w.Anna));
    }

    [Fact]
    public async Task The_receiver_cannot_pass_a_share_on()
    {
        await using var w = await World.CreateAsync();
        var dora = await w.W.PersonAsync("dora");
        await w.W.GroupAsync("Friends", w.Ben, dora);                                        // dora is in a group of ben, not of anna
        Assert.True((await w.ShareAsync(w.Anna, w.Ben.UserId, write: true)).Ok);

        // what ben "shares" is a row of ben's own name: it never matches the thing of anna
        Assert.True((await w.ShareAsync(w.Ben, dora.UserId, write: true)).Ok);
        Assert.Equal((false, false), await w.MayAsync(dora, w.Anna));
        Assert.Empty(await w.ListOfAsync(dora));
        Assert.Equal(w.Ben.UserId, Assert.Single(await w.WithAsync(dora)).Owner);
        Assert.Equal(1, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares where owner_id = $1", w.Anna.UserId));

        // and ben takes nothing of anna back or away
        await w.W.OkAsync(w.Ben, new UnshareThing(w.Shares), new UnshareThingInput(w.Ben.UserId, "list", "x"));
        Assert.Equal(1, await w.W.OkAsync(w.Ben, new UnshareAllWith(w.Shares), dora.UserId));
        Assert.Equal(0, await w.W.OkAsync(w.Ben, new UnshareAllWith(w.Shares), w.Anna.UserId));
        Assert.Equal((true, true), await w.MayAsync(w.Ben, w.Anna));
    }

    [Fact]
    public async Task Unshare_all_ends_the_shares_with_one_person_the_lists_are_paged_and_a_deleted_person_takes_their_rows_along()
    {
        await using var w = await World.CreateAsync();
        var emil = await w.W.PersonAsync("emil");
        await w.W.OkAsync(w.W.Admin, new AddGroupMember(w.W.Groups), new GroupMemberInput(w.Home, emil.UserId));
        foreach (var (to, item) in new[] { (w.Ben, "x"), (w.Ben, "y"), (emil, "x") }) Assert.True((await w.ShareAsync(w.Anna, to.UserId, item)).Ok);

        var first = await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery(Limit: 2));
        var rest = await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery(After: first.Next, Limit: 2));
        Assert.Equal(3, first.Items.Concat(rest.Items).Select(s => (s.Person, s.Item)).Distinct().Count());
        Assert.Null(rest.Next);
        Assert.Equal(2, (await w.W.OkAsync(w.Anna, new ListMyShares(w.Shares), new MySharesQuery("list", "x"))).Items.Count);
        var page = await w.W.OkAsync(w.Ben, new ListSharedWithMe(w.Shares), new SharedWithMeQuery(Limit: 1));
        Assert.Equal("x", Assert.Single(page.Items).Item);
        Assert.Equal("y", Assert.Single((await w.W.OkAsync(w.Ben, new ListSharedWithMe(w.Shares), new SharedWithMeQuery("list", page.Next, 1))).Items).Item);

        Assert.Equal(2, await w.W.OkAsync(w.Anna, new UnshareAllWith(w.Shares), w.Ben.UserId));
        await w.NothingForBenAsync();
        Assert.Equal((true, false), await w.MayAsync(emil, w.Anna));

        Assert.True((await w.W.Accounts.People.DeleteAsync(w.W.Admin, emil.UserId, TestAccounts.Ip, Ct)).Ok);
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_shares"));
        Assert.Equal(0, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log where person_id = $1", emil.UserId));
        Assert.Equal(4, await w.W.Db.ScalarAsync<long>("select count(*) from person_share_log where person_id = $1", w.Ben.UserId));
    }
}
