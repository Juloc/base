using System.Net;
using System.Text.RegularExpressions;
using Base.Data;
using Base.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Skeleton;

namespace Base.Tests;

/// <summary>
/// The budgets of a page, by count (the gate of CI): service calls, trips to the database, statements and size, with 10 000 made-up rows behind
/// the list. Milliseconds are measured by scripts/measure.sh, never asserted here: a count is the same on every machine and every run.
/// </summary>
public partial class PageBudgetTests
{
    [GeneratedRegex(@"calls=(\d+), trips=(\d+), statements=(\d+), bytes=(\d+)")]
    private static partial Regex Counts();

    private static async Task<(SkeletonKit Kit, TestPerson Member, TestPerson Viewer)> StartAsync(TestDb db, int items = 10_000)
    {
        var kit = await SkeletonKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");
        await kit.SeedItemsAsync(member.Id, items);
        return (kit, member, viewer);
    }

    [Fact]
    public async Task The_list_page_keeps_its_budgets_with_10000_rows()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, viewer) = await StartAsync(db);
        await using var _ = kit;
        var client = kit.Client;

        var response = await client.SendAsync(kit.Get("/", member.Token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        var m = Counts().Match(response.Headers.GetValues("X-Base-Counts").Single());
        Assert.True(m.Success, "X-Base-Counts is missing or malformed");
        Assert.Equal("calls=1, trips=2, statements=2", $"calls={m.Groups[1]}, trips={m.Groups[2]}, statements={m.Groups[3]}");
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(html), int.Parse(m.Groups[4].Value));
        Assert.InRange(int.Parse(m.Groups[4].Value), 1, 100_000);
        Assert.Contains("dur=", response.Headers.GetValues("Server-Timing").Single());
        foreach (var part in new[] { "shell;dur=", "data;dur=", "render;dur=", "total;dur=" }) Assert.Contains(part, response.Headers.GetValues("Server-Timing").Single());

        // 50 rows and a way to the next ones; the person's language is German
        Assert.Equal(51, Regex.Matches(html, "<tr>").Count); // the head row and 50 rows
        Assert.Matches("href=\"\\?after=[A-Za-z0-9_-]+\"", html);
        Assert.Contains("lang=\"de\"", html);
        Assert.Contains("Note &lt;", html);
        Assert.DoesNotContain("Note <", html);

        // no script, no inline style, no handler (SEC-02, PAGE-01 of the design)
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<style", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\sstyle\s*=", html);
        Assert.DoesNotMatch(@"<[^>]+\son[a-z]+\s*=", html);

        // the next page costs the same
        var next = Regex.Match(html, "href=\"(\\?after=[A-Za-z0-9_-]+)\"").Groups[1].Value;
        var second = await client.SendAsync(kit.Get("/" + next, member.Token));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.StartsWith("calls=1, trips=2, statements=2, ", second.Headers.GetValues("X-Base-Counts").Single());
        Assert.Equal(51, Regex.Matches(await second.Content.ReadAsStringAsync(), "<tr>").Count);
    }

    [Fact]
    public async Task No_session_goes_to_sign_in_and_a_role_without_the_permission_is_403()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, viewer) = await StartAsync(db, items: 10);
        await using var _ = kit;
        var client = kit.Client;
        var guest = await kit.AddPersonAsync("Test Guest", "guest");              // a role the app's table does not know has no permission at all

        Assert.Equal(HttpStatusCode.SeeOther, (await client.SendAsync(kit.Get("/", null))).StatusCode);
        Assert.Equal(HttpStatusCode.SeeOther, (await client.SendAsync(kit.Get("/", "no-such-session"))).StatusCode);
        var denied = await client.SendAsync(kit.Get("/", guest.Token));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.DoesNotContain("<table", await denied.Content.ReadAsStringAsync());
        // a viewer may read the list but sees no form
        var viewerPage = await (await client.SendAsync(kit.Get("/", viewer.Token))).Content.ReadAsStringAsync();
        Assert.Contains("Nothing on the list yet.", viewerPage);         // the viewer's own list is empty (the items belong to the member)
        Assert.DoesNotContain("action=\"/\"", viewerPage);      // no form of a new entry (the only form left is the sign-out button, which posts to /sign-out)
    }

    [Fact]
    public async Task Files_live_under_the_build_id_for_good_and_another_id_is_404()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, viewer) = await StartAsync(db);
        await using var _ = kit;
        var client = kit.Client;

        var html = await (await client.SendAsync(kit.Get("/", member.Token))).Content.ReadAsStringAsync();
        var css = Regex.Match(html, "href=\"(/a/([0-9a-f]{16})/tokens\\.css)\"");
        Assert.True(css.Success, "the head links the stylesheet under the build id");
        var file = await client.GetAsync(css.Groups[1].Value);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Contains("immutable", file.Headers.CacheControl!.ToString());
        Assert.Equal("text/css", file.Content.Headers.ContentType!.MediaType);
        Assert.Contains("--", await file.Content.ReadAsStringAsync());

        var br = new HttpRequestMessage(HttpMethod.Get, css.Groups[1].Value);
        br.Headers.Add("Accept-Encoding", "br");
        var compressed = await client.SendAsync(br);
        Assert.Equal("br", compressed.Content.Headers.ContentEncoding.Single());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/a/0000000000000000/tokens.css")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/a/{css.Groups[2].Value}/nothing.css")).StatusCode);
    }

    [Fact]
    public async Task The_read_source_refuses_a_write()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, _, _) = await StartAsync(db, items: 1);
        await using var _ = kit;
        var sources = (DataSources)kit.App.Services.GetService(typeof(DataSources))!;
        var ex = await Assert.ThrowsAnyAsync<Npgsql.PostgresException>(() => sources.Read.ExecAsync("insert into sk_items (id, user_id, title) values (gen_random_uuid(), gen_random_uuid(), 'x')", CancellationToken.None));
        Assert.Equal("25006", ex.SqlState); // read_only_sql_transaction
    }

    [Fact]
    public async Task A_post_is_one_service_call_one_read_trip_and_one_write_transaction_of_three_trips()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _) = await StartAsync(db, items: 10);
        await using var _ = kit;

        var post = await kit.Client.SendAsync(kit.Post("/", member, member.FormToken, SkeletonKit.Item("Buy milk", "two litres")));
        Assert.Equal(HttpStatusCode.SeeOther, post.StatusCode);
        // the read side: the caller statement is the only trip. The write side: the check of the session (AUTH-12) with BEGIN in the same send,
        // the insert, COMMIT: BEGIN (and the reset of the pooled connection) travel with the first command, so they are not trips of their own (decision 159).
        Assert.Equal("calls=1, trips=1, statements=1, wtrips=3, wstatements=2", SkeletonKit.Numbers(post));

        // an invalid input is refused before any transaction: no write trip at all; the page is loaded again for the answer (one read call, one more trip)
        var invalid = await kit.Client.SendAsync(kit.Post("/", member, member.FormToken, SkeletonKit.Item("")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Equal("calls=1, trips=2, statements=2, wtrips=0, wstatements=0", SkeletonKit.Numbers(invalid));

        // and the page itself still costs what it did, with the new row in it
        var page = await kit.Client.SendAsync(kit.Get("/", member.Token));
        Assert.Equal("calls=1, trips=2, statements=2, wtrips=0, wstatements=0", SkeletonKit.Numbers(page));
        Assert.Contains("Buy milk", await page.Content.ReadAsStringAsync());
    }
}
