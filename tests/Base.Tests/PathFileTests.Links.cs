using System.Net;
using System.Text.Json;
using Base.Accounts;
using Base.Data;
using Base.Web;
using Base.Web.Files;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Base.Tests;

// The share links of the files an app reaches by path (FILE-07, decision 687): the proof, the token, the public page and door with their one 404, the end of a link, the limit of 20, other people's links, the strict bytes.
public partial class PathFileTests
{
    private static readonly byte[] Text = "the file of the link"u8.ToArray();

    private static async Task<string> BodyAsync(HttpResponseMessage r) => await r.Content.ReadAsStringAsync(Ct);

    private static string Token => new('A', 43);

    [Fact]
    public async Task A_path_link_needs_a_fresh_proof_and_a_wrong_input_is_refused_before_the_proof()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/docs/a.txt", Text);
        w.Files.Put(w.Ann.Id, "rootfs", "/docs/a.txt", Text);
        await w.Db.ExecAsync("update sessions set confirmed_at = null");
        // not confirmed: refused with its purpose, nothing is made and the app is asked nothing
        var asked = await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/docs/a.txt", days = 7 });
        Assert.Equal(HttpStatusCode.Forbidden, asked.StatusCode);
        Assert.Contains("stepup.needed", await BodyAsync(asked));
        Assert.Contains("files.share", await BodyAsync(await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/docs/a.txt", days = 7 })));
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Empty(w.Files.Asked);
        // a wrong input is refused as wrong, whether or not the proof is there, and the app is not asked
        foreach (var confirmed in new[] { false, true })
        {
            if (confirmed) await w.ConfirmAsync(w.Ann);
            foreach (var (place, path, days) in new[] { ("mine", "/docs/a.txt", 0), ("mine", "/docs/a.txt", 2), ("mine", "/docs/a.txt", 8), ("mine", "/docs/a.txt", 31), ("mine", "/docs/a.txt", 90), ("mine", "/docs/a.txt", -1),
                ("mine", "/docs/../a.txt", 7), ("mine", "docs/a.txt", 7), ("mine", "/", 7), ("mine", "", 7), ("mine", "/docs\\a.txt", 7), ("mine", "/docs/a\u0001.txt", 7), ("../mine", "/docs/a.txt", 7), ("Mine", "/docs/a.txt", 7), ("", "/docs/a.txt", 7) })
            {
                var bad = await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place, path, days });
                Assert.True(bad.StatusCode == HttpStatusCode.BadRequest, $"{place} {path} {days}: {(int)bad.StatusCode}");
                Assert.DoesNotContain("stepup.needed", await BodyAsync(bad));
            }
        }
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Empty(w.Files.Asked);
        // the door's own guard: no session, no origin, no header
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, null, new { place = "mine", path = "/docs/a.txt", days = 7 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/docs/a.txt", days = 7 }, origin: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/docs/a.txt", days = 7 }, header: false)).StatusCode);
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        // the app says no: a place it does not allow, a folder, a file that is not there: nothing is made
        foreach (var (place, path) in new[] { ("rootfs", "/docs/a.txt"), ("mine", "/docs"), ("mine", "/missing.txt"), ("elsewhere", "/docs/a.txt") })
        {
            var r = await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place, path, days = 7 });
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.Contains("paths.not_found", await BodyAsync(r));
        }
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        // confirmed and right: made, and the app is told
        var made = await w.LinkAsync(w.Ann, "mine", "/docs/a.txt", 7);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", made.Token);
        Assert.Equal(1L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Equal(w.Now.AddDays(7), made.Expires);
        Assert.Equal(["made mine /docs/a.txt 7"], w.Files.Changes);
        foreach (var days in new[] { 1, 30 }) await w.LinkAsync(w.Ann, "mine", "/docs/a.txt", days);
        Assert.Equal(3L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
    }

    [Fact]
    public async Task The_token_is_shown_once_and_no_row_or_history_line_holds_it()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/docs/a.txt", Text);
        var (id, token, _) = await w.LinkAsync(w.Ann, "mine", "/docs/a.txt", 7);
        var hash = await w.Db.ScalarAsync<byte[]>("select token_hash from path_links");
        Assert.Equal(FileRules.HashOf(token), hash);
        Assert.Equal(32, hash.Length);
        // the token is in no text column of any table, the hash in no table but its own
        var tables = await w.Db.Data.QueryAsync("select table_name from information_schema.tables where table_schema = current_schema() and table_type = 'BASE TABLE'", r => r.GetString(0), Ct);
        foreach (var table in tables)
        {
            var dump = await w.Db.ScalarAsync<string>($"select coalesce(string_agg(t::text, ' '), '') from {table} t");
            Assert.DoesNotContain(token, dump);
            if (table != "path_links") Assert.DoesNotContain(Convert.ToHexString(hash).ToLowerInvariant(), dump.Replace("\\x", ""), StringComparison.Ordinal);
        }
        // the list never has it, in any shape; nor does a second look at the link
        var list = await BodyAsync(await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks + "?place=mine&path=%2Fdocs%2Fa.txt", w.Ann));
        Assert.DoesNotContain(token, list);
        Assert.DoesNotContain("token", list, StringComparison.OrdinalIgnoreCase);
        using (var doc = JsonDocument.Parse(list))
        {
            var one = Assert.Single(doc.RootElement.EnumerateArray());
            Assert.Equal(["created", "downloads", "expires", "id", "name", "path", "place"], one.EnumerateObject().Select(p => p.Name).Order().ToArray());
            Assert.Equal(id, one.GetProperty("id").GetString());
            Assert.Equal("a.txt", one.GetProperty("name").GetString());
        }
        // the history says it was made, where, for how long and for which path, never the token; and what the public side did leaves no token in a log either
        Assert.Equal("path.link.created place=mine days=7 path=/docs/a.txt", await w.Db.ScalarAsync<string>("select event || ' ' || detail from account_audit where event = 'path.link.created'"));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + token + "/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync("/s/" + token[..^1] + (token[^1] == 'A' ? "B" : "A") + "/file")).StatusCode);
        // taking it back: a line with the place and the path, and the app is told
        await w.ConfirmAsync(w.Ann);
        Assert.Equal(HttpStatusCode.NoContent, (await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{id}", w.Ann)).StatusCode);
        Assert.Equal("path.link.revoked place=mine path=/docs/a.txt", await w.Db.ScalarAsync<string>("select event || ' ' || detail from account_audit where event = 'path.link.revoked'"));
        Assert.Equal(["made mine /docs/a.txt 7", "ended mine /docs/a.txt 0"], w.Files.Changes);
        foreach (var line in await w.Db.Data.QueryAsync("select event || ' ' || coalesce(detail, '') from account_audit", r => r.GetString(0), Ct)) Assert.DoesNotContain(token, line);
        Assert.DoesNotContain(token, w.Kit.Logs.All);
    }

    private static async Task<(HttpStatusCode Status, string Body)> LookAsync(PWorld w, string url) { var r = await w.GetAsync(url); return (r.StatusCode, await BodyAsync(r)); }

    [Fact]
    public async Task Every_refusal_of_the_public_page_and_door_is_the_same_404_and_guessing_turns_into_429()
    {
        await using var w = await PWorld.CreateAsync();
        var ann = w.Ann.Id;
        var clock = w.Kit.Accounts.Clock;
        w.Files.Put(ann, "mine", "/a.txt", Text);
        w.Files.Put(ann, "shared", "/b.txt", Text);
        // the answers of a token nobody ever made: the page and the door
        var unknownPage = await LookAsync(w, "/s/" + Token);
        var unknownDoor = await LookAsync(w, "/s/" + Token + "/file");
        Assert.Equal(HttpStatusCode.NotFound, unknownPage.Status);
        Assert.Equal(HttpStatusCode.NotFound, unknownDoor.Status);
        int quiet = 0;
        async Task Same(string token, string why)
        {
            if (quiet++ % 2 == 0) clock.Advance(TimeSpan.FromSeconds(61));                 // the budget of misses is a minute; a refusal is two misses (page and door)
            Assert.Equal(unknownPage, await LookAsync(w, "/s/" + token));
            Assert.Equal(unknownDoor, await LookAsync(w, "/s/" + token + "/file"));
            Assert.True(true, why);
        }
        // a link that works is the control
        var live = await w.LinkAsync(w.Ann, "mine", "/a.txt", 30);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + live.Token)).StatusCode);
        Assert.Equal(Text, await (await w.GetAsync("/s/" + live.Token + "/file")).Content.ReadAsByteArrayAsync(Ct));

        // a wrong shape never reaches the database (and the app): short, long, other characters
        var asked = w.Files.Asked.Count;
        foreach (var bad in new[] { "abc", new string('A', 42), new string('A', 44), new string('A', 42) + "+", new string('A', 42) + "=", "%20" + new string('A', 40), "..%2F..%2Fetc" }) await Same(bad, "shape");
        Assert.Equal(asked, w.Files.Asked.Count);

        // taken back
        var gone = await w.LinkAsync(w.Ann, "mine", "/a.txt", 30);
        await w.Db.ExecAsync("delete from path_links where id = $1", Guid.Parse(gone.Id));
        await Same(gone.Token, "taken back");
        // the file is gone, a folder now, or no longer visible to the app
        var removed = await w.LinkAsync(w.Ann, "shared", "/b.txt", 30);
        File.Delete(w.Files.FileOf(ann, "shared", "/b.txt"));
        await Same(removed.Token, "removed");
        Directory.CreateDirectory(w.Files.FileOf(ann, "shared", "/b.txt"));
        await Same(removed.Token, "a folder now");
        Directory.Delete(w.Files.FileOf(ann, "shared", "/b.txt"));
        w.Files.Put(ann, "shared", "/b.txt", Text);
        w.Files.Throws = true;
        await Same(live.Token, "the app fails");
        w.Files.Throws = false;
        w.Files.LieAboutLength = 1;
        await Same(live.Token, "the app opens another length than it said");
        w.Files.LieAboutLength = 0;
        w.Files.LieAboutModified = TimeSpan.FromSeconds(5);
        await Same(live.Token, "the app opens a file with another time than it said");
        w.Files.LieAboutModified = TimeSpan.Zero;
        // its maker is blocked
        var other = await w.LinkAsync(w.Ann, "mine", "/a.txt", 30);
        await w.Db.ExecAsync("update users set state = 'blocked' where id = $1", ann);
        await Same(other.Token, "blocked");
        await w.Db.ExecAsync("update users set state = 'active' where id = $1", ann);
        // it ran out (the day's link, two days later)
        var shortLived = await w.LinkAsync(w.Ann, "mine", "/a.txt", 1);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + shortLived.Token)).StatusCode);
        clock.Advance(TimeSpan.FromDays(2));
        await Same(shortLived.Token, "expired");

        // guessing: ten misses a minute, then 429 with a time to wait; a real link is not in the way until the minute's 60 are used
        clock.Advance(TimeSpan.FromSeconds(61));
        var fresh = await w.LinkAsync(w.Ann, "mine", "/a.txt", 30);
        clock.Advance(TimeSpan.FromSeconds(61));
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync($"/s/{Token[..40]}{i:D3}")).StatusCode);
        var slow = await w.GetAsync($"/s/{Token[..40]}999");
        Assert.Equal(HttpStatusCode.TooManyRequests, slow.StatusCode);
        Assert.NotNull(slow.Headers.RetryAfter);
        var slowDoor = await w.GetAsync($"/s/{Token[..40]}998/file");
        Assert.Equal(HttpStatusCode.TooManyRequests, slowDoor.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + fresh.Token)).StatusCode);                  // the owner's real link works in the same minute
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + fresh.Token + "/file")).StatusCode);
        while ((await w.GetAsync("/s/" + fresh.Token)).StatusCode == HttpStatusCode.OK) { /* up to the 60 of the minute */ }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await w.GetAsync("/s/" + fresh.Token)).StatusCode);
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + fresh.Token)).StatusCode);
    }

    [Fact]
    public async Task A_changed_size_or_time_or_a_blocked_maker_ends_the_link()
    {
        await using var w = await PWorld.CreateAsync();
        var file = w.Files.FileOf(w.Ann.Id, "mine", "/a.txt");
        w.Files.Put(w.Ann.Id, "mine", "/a.txt", Text);
        var original = File.GetLastWriteTimeUtc(file);
        var link = await w.LinkAsync(w.Ann, "mine", "/a.txt", 30);
        async Task<HttpStatusCode> PageAsync() { w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(61)); return (await w.GetAsync("/s/" + link.Token)).StatusCode; }
        Assert.Equal(HttpStatusCode.OK, await PageAsync());
        // the same bytes at another time: not the file the link was made for
        File.SetLastWriteTimeUtc(file, original.AddMinutes(1));
        Assert.Equal(HttpStatusCode.NotFound, await PageAsync());
        File.SetLastWriteTimeUtc(file, original);
        Assert.Equal(HttpStatusCode.OK, await PageAsync());                                      // what the link was made for is there again: it opens (nothing was deleted)
        // another size
        File.WriteAllBytes(file, [.. Text, 1]);
        File.SetLastWriteTimeUtc(file, original);
        Assert.Equal(HttpStatusCode.NotFound, await PageAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync("/s/" + link.Token + "/file")).StatusCode);
        // the same size with other bytes but the same time cannot be told and is not claimed; the time of a real edit differs
        File.WriteAllBytes(file, Text);
        File.SetLastWriteTimeUtc(file, original);
        Assert.Equal(HttpStatusCode.OK, await PageAsync());
        // the maker is blocked: the link does not work, and works again when they are not
        await w.Db.ExecAsync("update users set state = 'blocked' where id = $1", w.Ann.Id);
        Assert.Equal(HttpStatusCode.NotFound, await PageAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync("/s/" + link.Token + "/file")).StatusCode);
        await w.Db.ExecAsync("update users set state = 'active' where id = $1", w.Ann.Id);
        Assert.Equal(HttpStatusCode.OK, await PageAsync());
        // the person who made the link is deleted: the row goes with them
        await w.Db.ExecAsync("delete from users where id = $1", w.Ann.Id);
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Equal(HttpStatusCode.NotFound, await PageAsync());
        // the reading is AS THE MAKER: the app was asked for ann, as a share, never for another person
        Assert.All(w.Files.Asked.Where(a => a.StartsWith("open", StringComparison.Ordinal)), a => Assert.Contains("Share", a));
    }

    [Fact]
    public async Task Ending_under_a_folder_ends_its_links_and_those_below_and_escapes_like_wildcards()
    {
        await using var w = await PWorld.CreateAsync();
        var (ann, ben) = (w.Ann.Id, w.Ben.Id);
        foreach (var path in new[] { "/docs/a.txt", "/docs/sub/b.txt", "/docs2/c.txt", "/docsx.txt", "/100%_done/d.txt", "/100abc_done/e.txt", "/a_b/x.txt", "/axb/y.txt", "/back\\slash/f.txt", "/z.txt" })
            if (!path.Contains('\\')) w.Files.Put(ann, "mine", path, Text);
        foreach (var path in new[] { "/docs/a.txt", "/docs/sub/b.txt" }) { w.Files.Put(ann, "shared", path, Text); }
        w.Files.Put(ben, "mine", "/docs/a.txt", Text);
        var links = w.Service<PathLinks>();
        async Task<Dictionary<string, string>> MakeAsync()
        {
            await w.Db.ExecAsync("delete from path_links");
            var tokens = new Dictionary<string, string>();
            foreach (var path in new[] { "/docs/a.txt", "/docs/sub/b.txt", "/docs2/c.txt", "/docsx.txt", "/100%_done/d.txt", "/100abc_done/e.txt", "/a_b/x.txt", "/axb/y.txt", "/z.txt" }) tokens["ann mine " + path] = (await w.LinkAsync(w.Ann, "mine", path)).Token;
            foreach (var path in new[] { "/docs/a.txt", "/docs/sub/b.txt" })
            {
                tokens["ann shared " + path] = (await w.LinkAsync(w.Ann, "shared", path)).Token;
                tokens["ben shared " + path] = (await w.LinkAsync(w.Ben, "shared", path)).Token;
            }
            tokens["ben mine /docs/a.txt"] = (await w.LinkAsync(w.Ben, "mine", "/docs/a.txt")).Token;
            return tokens;
        }
        async Task<string[]> OpenAsync(Dictionary<string, string> tokens)
        {
            var open = new List<string>();
            foreach (var (name, token) in tokens)
            {
                w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(61));
                if ((await w.GetAsync("/s/" + token)).StatusCode == HttpStatusCode.OK) open.Add(name);
            }
            return [.. open.Order()];
        }
        w.Files.Put(ben, "shared", "/docs/a.txt", Text);              // the shared place is one folder: ben's link is of the same file
        w.Files.Put(ben, "shared", "/docs/sub/b.txt", Text);

        // a folder in a place that is everybody's: the links of everybody under it end, the siblings that only share a prefix stay
        var t = await MakeAsync();
        Assert.Equal(14, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Equal(4, await links.EndUnderAsync("shared", "/docs", null, Ct));
        Assert.Equal(["ann mine /100%_done/d.txt", "ann mine /100abc_done/e.txt", "ann mine /a_b/x.txt", "ann mine /axb/y.txt", "ann mine /docs/a.txt", "ann mine /docs/sub/b.txt", "ann mine /docs2/c.txt", "ann mine /docsx.txt", "ann mine /z.txt", "ben mine /docs/a.txt"], await OpenAsync(t));

        // the folder of one person in a place that is each person's own: only theirs end (the owner narrows it), a trailing slash is the same folder
        t = await MakeAsync();
        Assert.Equal(2, await links.EndUnderAsync("mine", "/docs/", ann, Ct));
        var open = await OpenAsync(t);
        Assert.DoesNotContain("ann mine /docs/a.txt", open);
        Assert.DoesNotContain("ann mine /docs/sub/b.txt", open);
        Assert.Contains("ben mine /docs/a.txt", open);
        Assert.Contains("ann mine /docs2/c.txt", open);
        Assert.Contains("ann mine /docsx.txt", open);
        Assert.Contains("ann shared /docs/a.txt", open);                                                   // another place

        // one file: only that path (and what is below it, which a file has not)
        t = await MakeAsync();
        Assert.Equal(1, await links.EndUnderAsync("mine", "/docs/sub/b.txt", ann, Ct));
        Assert.DoesNotContain("ann mine /docs/sub/b.txt", await OpenAsync(t));

        // the wildcards of LIKE are no wildcards: "%" and "_" in a name end that folder and no other
        t = await MakeAsync();
        Assert.Equal(1, await links.EndUnderAsync("mine", "/100%_done", ann, Ct));
        open = await OpenAsync(t);
        Assert.DoesNotContain("ann mine /100%_done/d.txt", open);
        Assert.Contains("ann mine /100abc_done/e.txt", open);
        Assert.Equal(1, await links.EndUnderAsync("mine", "/a_b", ann, Ct));
        open = await OpenAsync(t);
        Assert.DoesNotContain("ann mine /a_b/x.txt", open);
        Assert.Contains("ann mine /axb/y.txt", open);
        Assert.Equal(0, await links.EndUnderAsync("mine", "/back\\slash", ann, Ct));                       // a backslash in a path is no escape either

        // the place itself: every link of that place for that owner; "/" and "" are the same
        t = await MakeAsync();
        Assert.Equal(9, await links.EndUnderAsync("mine", "/", ann, Ct));
        open = await OpenAsync(t);
        Assert.Equal(["ann shared /docs/a.txt", "ann shared /docs/sub/b.txt", "ben mine /docs/a.txt", "ben shared /docs/a.txt", "ben shared /docs/sub/b.txt"], open);
        Assert.Equal(0, await links.EndUnderAsync("mine", "", ann, Ct));
        Assert.Equal(1, await links.EndUnderAsync("mine", "", null, Ct));                                   // without an owner: everybody's in that place
    }

    [Fact]
    public async Task At_most_20_live_links_per_path_even_when_two_come_together()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/a.txt", Text);
        w.Files.Put(w.Ann.Id, "mine", "/other.txt", Text);
        w.Files.Put(w.Ben.Id, "mine", "/a.txt", Text);
        for (var i = 0; i < 18; i++) await w.LinkAsync(w.Ann, "mine", "/a.txt", 1);
        // five come together: exactly two fit
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/a.txt", days = 7 })));
        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        var refused = results.Where(r => r.StatusCode != HttpStatusCode.OK).ToArray();
        Assert.Equal(3, refused.Length);
        foreach (var r in refused)
        {
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Contains("paths.too_many_links", await BodyAsync(r));
        }
        Assert.Equal(20L, await w.Db.ScalarAsync<long>("select count(*) from path_links where user_id = $1 and path = '/a.txt'", w.Ann.Id));
        Assert.Equal(20, w.Files.Changes.Count);                                                           // the app was told of the ones that were made only
        // another path, and the same path of another person, have their own twenty
        await w.LinkAsync(w.Ann, "mine", "/other.txt");
        await w.LinkAsync(w.Ben, "mine", "/a.txt");
        // taking one back makes room, and so does the end of a day's links
        var id = (await w.Db.ScalarAsync<Guid>("select id from path_links where user_id = $1 and path = '/a.txt' limit 1", w.Ann.Id)).ToString();
        await w.ConfirmAsync(w.Ann);
        Assert.Equal(HttpStatusCode.NoContent, (await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{id}", w.Ann)).StatusCode);
        await w.LinkAsync(w.Ann, "mine", "/a.txt");
        Assert.Equal(HttpStatusCode.Conflict, (await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ann, new { place = "mine", path = "/a.txt", days = 7 })).StatusCode);
        w.Kit.Accounts.Clock.Advance(TimeSpan.FromDays(2));                                                  // eighteen were a day's
        await w.ConfirmAsync(w.Ann);
        await w.LinkAsync(w.Ann, "mine", "/a.txt");
    }

    [Fact]
    public async Task Another_persons_link_cannot_be_listed_or_taken_back()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/a.txt", Text);
        w.Files.Put(w.Ann.Id, "shared", "/s.txt", Text);
        var one = await w.LinkAsync(w.Ann, "mine", "/a.txt");
        var two = await w.LinkAsync(w.Ann, "shared", "/s.txt");
        foreach (var url in new[] { PathFilePathsLinks, PathFilePathsLinks + "?place=mine", PathFilePathsLinks + "?place=mine&path=%2Fa.txt", PathFilePathsLinks + "?place=shared&path=%2Fs.txt" })
        {
            Assert.Equal("[]", await BodyAsync(await w.ApiAsync(HttpMethod.Get, url, w.Ben)));
            Assert.NotEqual("[]", await BodyAsync(await w.ApiAsync(HttpMethod.Get, url, w.Ann)).ContinueWith(t => t.Result.Contains("\"id\"") ? "x" : "[]", Ct));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks, null)).StatusCode);
        // ann sees both, narrowed by place
        using (var doc = JsonDocument.Parse(await BodyAsync(await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks, w.Ann)))) Assert.Equal(2, doc.RootElement.GetArrayLength());
        using (var doc = JsonDocument.Parse(await BodyAsync(await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks + "?place=shared", w.Ann)))) Assert.Equal(two.Id, Assert.Single(doc.RootElement.EnumerateArray()).GetProperty("id").GetString());
        // a wrong query is refused
        Assert.Equal(HttpStatusCode.BadRequest, (await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks + "?path=%2Fa.txt", w.Ann)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.ApiAsync(HttpMethod.Get, PathFilePathsLinks + "?place=mine&path=..%2Fa.txt", w.Ann)).StatusCode);
        // ben cannot take it back: the same not found as for an id that is not there; nothing changed, nothing was written
        await w.ConfirmAsync(w.Ben);
        foreach (var id in new[] { one.Id, Guid.NewGuid().ToString() })
        {
            var r = await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{id}", w.Ben);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.Contains("paths.not_found", await BodyAsync(r));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await w.ApiAsync(HttpMethod.Delete, "/api/path-links/not-an-id", w.Ben)).StatusCode);
        Assert.Equal(2L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from account_audit where event = 'path.link.revoked'"));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + one.Token)).StatusCode);
        // ben has no such file at his "mine": he cannot make a link to ann's, even naming the same path
        var forged = await w.ApiAsync(HttpMethod.Post, PathFilePathsLinks, w.Ben, new { place = "mine", path = "/a.txt", days = 7 });
        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
        // taking one back needs the proof too, and ann's own works
        await w.Db.ExecAsync("update sessions set confirmed_at = null where user_id = $1", w.Ann.Id);
        var needs = await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{one.Id}", w.Ann);
        Assert.Equal(HttpStatusCode.Forbidden, needs.StatusCode);
        Assert.Contains("stepup.needed", await BodyAsync(needs));
        Assert.Equal(2L, await w.Db.ScalarAsync<long>("select count(*) from path_links"));
        await w.ConfirmAsync(w.Ann);
        Assert.Equal(HttpStatusCode.NoContent, (await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{one.Id}", w.Ann)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await w.ApiAsync(HttpMethod.Delete, $"/api/path-links/{one.Id}", w.Ann)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync("/s/" + one.Token)).StatusCode);
    }

    [Fact]
    public async Task The_public_bytes_are_an_attachment_with_strict_headers_and_only_a_picture_may_be_inline()
    {
        await using var w = await PWorld.CreateAsync();
        var ann = w.Ann.Id;
        var png = Picture(120, 60);
        var files = new (string Path, byte[] Bytes)[]
        {
            ("/archive.zip", Zip), ("/page.html", "<!doctype html><script>alert(1)</script>"u8.ToArray()), ("/vector.png", "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray()),
            ("/pic.png", png), ("/photo.jpg", Picture(40, 40, ".jpg")), ("/doc.pdf", "%PDF-1.7\n%...."u8.ToArray()), ("/a<b>&\"c\".zip", Zip), ("/tiny.txt", "x"u8.ToArray()),
        };
        var tokens = new Dictionary<string, string>();
        foreach (var (path, bytes) in files) { w.Files.Put(ann, "mine", path, bytes); tokens[path] = (await w.LinkAsync(w.Ann, "mine", path, 30)).Token; }
        w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(61));
        var n = 0;
        async Task<HttpResponseMessage> Door(string path, bool inline = false)
        {
            if (n++ % 20 == 0) w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(61));
            return await w.GetAsync("/s/" + tokens[path] + "/file" + (inline ? "?inline=1" : ""));
        }
        // every file is an attachment of no known type, with the headers that keep it from running as anything
        foreach (var (path, bytes) in files)
        {
            foreach (var inline in new[] { false, true })
            {
                var r = await Door(path, inline);
                var picture = path is "/pic.png" or "/photo.jpg" && inline;
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                Assert.Equal(bytes, await r.Content.ReadAsByteArrayAsync(Ct));
                Assert.Equal(bytes.Length, r.Content.Headers.ContentLength);
                Assert.Equal(picture ? (path == "/pic.png" ? "image/png" : "image/jpeg") : "application/octet-stream", r.Content.Headers.ContentType!.MediaType);
                Assert.Equal(picture ? "inline" : "attachment", r.Content.Headers.ContentDisposition!.DispositionType);
                Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
                Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
                Assert.Equal("same-origin", r.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
                Assert.Contains("sandbox", r.Headers.GetValues("Content-Security-Policy").Single());
                Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
                Assert.Equal("no-store", r.Headers.CacheControl!.ToString());
                Assert.Null(r.Headers.ETag);
                Assert.DoesNotContain(r.Headers, h => h.Key == "Set-Cookie");
            }
        }
        // the name is cleaned and encoded: never a path, never a break in the header
        var odd = await Door("/a<b>&\"c\".zip");
        Assert.Equal("a_b_&_c_.zip", odd.Content.Headers.ContentDisposition!.FileName ?? odd.Content.Headers.ContentDisposition.FileNameStar);
        Assert.Equal("archive.zip", (await Door("/archive.zip")).Content.Headers.ContentDisposition!.FileName);
        // a picture by its bytes only: a file named png that holds markup is no picture, and a zip never is
        Assert.Equal("application/octet-stream", (await Door("/vector.png", inline: true)).Content.Headers.ContentType!.MediaType);
        Assert.Equal("application/octet-stream", (await Door("/doc.pdf", inline: true)).Content.Headers.ContentType!.MediaType);
        // every request of the bytes counts, the page does not
        Assert.Equal(2, await w.Db.ScalarAsync<int>("select downloads from path_links where path = '/tiny.txt'"));      // the two requests of the loop above
        await w.GetAsync("/s/" + tokens["/tiny.txt"]);
        Assert.Equal(2, await w.Db.ScalarAsync<int>("select downloads from path_links where path = '/tiny.txt'"));
        Assert.Equal("x", await (await Door("/tiny.txt")).Content.ReadAsStringAsync(Ct));
        Assert.Equal(3, await w.Db.ScalarAsync<int>("select downloads from path_links where path = '/tiny.txt'"));
        // the door answers a GET only
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await w.Kit.Client.PostAsync("/s/" + tokens["/tiny.txt"] + "/file", new StringContent(""), Ct)).StatusCode);
    }

    [Fact]
    public async Task The_public_page_shows_name_size_and_end_with_a_download_and_the_picture_of_a_picture_and_needs_no_script()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/the folder/archive<1>.zip", Zip);
        w.Files.Put(w.Ann.Id, "mine", "/the folder/pic.png", Picture(120, 60));
        var zip = (await w.LinkAsync(w.Ann, "mine", "/the folder/archive<1>.zip", 7)).Token;
        var pic = (await w.LinkAsync(w.Ann, "mine", "/the folder/pic.png", 7)).Token;
        var (r, html) = await w.Kit.VisitAsync("/s/" + zip, null);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Shared file", html);
        Assert.Contains("archive&lt;1&gt;.zip", html);                                         // the name, written as text
        Assert.DoesNotContain("archive<1>", html);
        Assert.Contains($"href=\"/s/{zip}/file\"", html);
        Assert.Contains("Download", html);
        Assert.Contains("works until", html);
        Assert.Contains(" · ", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("the folder", html);                                            // not the place and not the path
        Assert.DoesNotContain("mine", html.Replace("shared", ""), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", r.Headers.CacheControl!.ToString());
        // a picture is shown from the inline door
        var (_, picHtml) = await w.Kit.VisitAsync("/s/" + pic, null);
        Assert.Contains($"src=\"/s/{pic}/file?inline=1\"", picHtml);
        Assert.Contains("share-pic", picHtml);
        Assert.Contains("alt=\"pic.png\"", picHtml);
        Assert.Contains($"href=\"/s/{pic}/file\"", picHtml);
        Assert.DoesNotContain("<script", picHtml);
        // in German for a browser that asks for it
        var (_, de) = await w.Kit.VisitAsync("/s/" + zip, null, acceptLanguage: "de");
        Assert.Contains("Geteilte Datei", de);
        Assert.Contains("Herunterladen", de);
        Assert.Contains("gilt bis", de);
        // a wrong token is the base's 404 page, not a bare answer
        var asBrowser = w.Kit.Get("/s/" + Token);
        asBrowser.Headers.Add("Accept", "text/html");
        var missing = await w.Kit.Client.SendAsync(asBrowser, Ct);
        var notFound = await missing.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("<html", notFound);
        Assert.DoesNotContain("Shared file", notFound);
        // a person who is signed in sees the same page
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + zip, w.Ben)).StatusCode);
    }

    [Fact]
    public async Task At_most_six_streams_of_one_maker_are_open_at_once()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/a.txt", Text);
        w.Files.Put(w.Ben.Id, "mine", "/b.txt", Text);
        var ann = (await w.LinkAsync(w.Ann, "mine", "/a.txt", 30)).Token;
        var ben = (await w.LinkAsync(w.Ben, "mine", "/b.txt", 30)).Token;
        w.Files.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Kit.Accounts.Clock.Advance(TimeSpan.FromSeconds(61));
        var held = Enumerable.Range(0, 6).Select(_ => w.GetAsync("/s/" + ann + "/file")).ToArray();
        for (var i = 0; i < 500 && w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)) < 6; i++) await Task.Delay(20, Ct);
        Assert.Equal(6, w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)));
        var seventh = await w.GetAsync("/s/" + ann + "/file");
        Assert.Equal(HttpStatusCode.TooManyRequests, seventh.StatusCode);
        Assert.Equal(6, w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)));              // the app was not asked a seventh time
        Assert.Equal(HttpStatusCode.TooManyRequests, (await w.GetAsync("/s/" + ann)).StatusCode);                // nor for the page
        var other = w.GetAsync("/s/" + ben + "/file");                                                           // another maker has his own six
        for (var i = 0; i < 500 && w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)) < 7; i++) await Task.Delay(20, Ct);
        w.Files.Hold.SetResult();
        foreach (var r in held) Assert.Equal(HttpStatusCode.OK, (await r).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/s/" + ann + "/file")).StatusCode);                  // the places came back
    }

    [Fact]
    public async Task A_start_with_PathFiles_but_no_IPathFiles_stops_with_a_sentence_that_says_what_to_do()
    {
        var e = await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => { await using var w = await PWorld.CreateAsync(register: false); });
        Assert.Contains("IPathFiles", e.Message);
    }

    [Fact]
    public async Task The_doors_are_not_mapped_without_PathFiles()
    {
        await using (var off = await PWorld.CreateAsync(optionsOff: true))
        {
            off.Files.Put(off.Ann.Id, "mine", "/a.png", Picture(64, 64));
            Assert.Equal(HttpStatusCode.NotFound, (await off.GetAsync(Thumb("mine", "/a.png"), off.Ann)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await off.GetAsync("/s/" + Token)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await off.GetAsync("/s/" + Token + "/file")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await off.ApiAsync(HttpMethod.Get, PathFilePathsLinks, off.Ann)).StatusCode);
            await off.ConfirmAsync(off.Ann);
            Assert.Equal(HttpStatusCode.NotFound, (await off.ApiAsync(HttpMethod.Post, PathFilePathsLinks, off.Ann, new { place = "mine", path = "/a.png", days = 7 })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await off.ApiAsync(HttpMethod.Delete, $"/api/path-links/{Guid.NewGuid()}", off.Ann)).StatusCode);
            Assert.DoesNotContain(off.Kit.App.Services.GetServices<IHostedService>(), s => s is PathThumbSweeper);
            var options = off.Service<BaseAppOptions>();
            Assert.DoesNotContain(RawDoors.Of(options), d => d.Path.StartsWith("/s/", StringComparison.Ordinal) || d.Path.StartsWith("/paths", StringComparison.Ordinal));
            Assert.DoesNotContain(ServiceEndpoints.Declared(off.Kit.App.Services, options.Doors), d => d.Path.StartsWith("/api/path-links", StringComparison.Ordinal));
            Assert.Empty(off.Files.Asked);
            Assert.Empty(MappedPathRoutes(off));
        }
        // thumbnails only
        await using (var thumbs = await PWorld.CreateAsync(new PathFilesOptions(Share: false, Thumbs: true)))
        {
            thumbs.Files.Put(thumbs.Ann.Id, "mine", "/a.png", Picture(64, 64));
            Assert.Equal(HttpStatusCode.OK, (await thumbs.GetAsync(Thumb("mine", "/a.png"), thumbs.Ann)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await thumbs.GetAsync("/s/" + Token)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await thumbs.GetAsync("/s/" + Token + "/file")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await thumbs.ApiAsync(HttpMethod.Get, PathFilePathsLinks, thumbs.Ann)).StatusCode);
            Assert.Single(thumbs.Kit.App.Services.GetServices<IHostedService>().OfType<PathThumbSweeper>());
            Assert.Equal(["GET /paths/thumb"], MappedPathRoutes(thumbs));
        }
        // links only
        await using (var share = await PWorld.CreateAsync(new PathFilesOptions(Share: true, Thumbs: false)))
        {
            share.Files.Put(share.Ann.Id, "mine", "/a.png", Picture(64, 64));
            Assert.Equal(HttpStatusCode.NotFound, (await share.GetAsync(Thumb("mine", "/a.png"), share.Ann)).StatusCode);
            var link = await share.LinkAsync(share.Ann, "mine", "/a.png");
            Assert.Equal(HttpStatusCode.OK, (await share.GetAsync("/s/" + link.Token)).StatusCode);
            Assert.DoesNotContain(share.Kit.App.Services.GetServices<IHostedService>(), s => s is PathThumbSweeper);
            Assert.Equal(["GET /s/{token}/file"], MappedPathRoutes(share));
        }
    }

    private static string[] MappedPathRoutes(PWorld w) => [.. w.Service<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText is "/paths/thumb" or "/s/{token}/file")
        .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(m => m + " " + e.RoutePattern.RawText)).Order()];

    [Fact]
    public async Task The_doors_of_the_part_are_exactly_the_list_of_raw_doors_with_their_proofs()
    {
        await using var w = await PWorld.CreateAsync();
        var options = w.Service<BaseAppOptions>();
        Assert.Equal(["GET /paths/thumb", "GET /s/{token}/file"], MappedPathRoutes(w));
        var listed = RawDoors.PathFiles(options.PathFiles!).Select(d => d.Method + " " + d.Path).Order().ToArray();
        Assert.Equal(listed, MappedPathRoutes(w));
        Assert.Equal(DoorProof.Session, RawDoors.PathFiles(options.PathFiles!).Single(d => d.Path == "/paths/thumb").Proof);
        Assert.Equal(DoorProof.Link, RawDoors.PathFiles(options.PathFiles!).Single(d => d.Path == Base.Ui.PathFilePaths.ShareFilePattern).Proof);
        Assert.Equal(RawDoors.PathFiles(options.PathFiles!), RawDoors.Of(options).Where(d => d.Path is "/paths/thumb" or "/s/{token}/file"));
        // the JSON doors are services, on the list a test compares with what the host maps (HubPageTests), and the page is a page
        var declared = ServiceEndpoints.Declared(w.Kit.App.Services, options.Doors).Where(d => d.Path.StartsWith("/api/path-links", StringComparison.Ordinal)).Select(d => d.Method + " " + d.Path).Order().ToArray();
        Assert.Equal(["DELETE /api/path-links/{id}", "GET /api/path-links", "POST /api/path-links"], declared);
        // an app cannot declare one of them as its own
        Assert.Throws<InvalidOperationException>(() => RawDoors.Check(options with { RawDoors = [new RawDoor("GET", "/paths/thumb", DoorProof.None)] }));
        Assert.Throws<InvalidOperationException>(() => RawDoors.Check(options with { RawDoors = [new RawDoor("GET", "/s/{code}/file", DoorProof.None)] }));
        // the start refuses a base-wide path no door may use
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync("/api/health")).StatusCode);
    }
}
