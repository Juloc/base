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
    private const string Member = "member-token", Viewer = "viewer-token";

    [GeneratedRegex(@"calls=(\d+), trips=(\d+), statements=(\d+), bytes=(\d+)")]
    private static partial Regex Counts();

    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(TestDb db)
    {
        var app = SkeletonHost.Build([], b =>
        {
            b.Configuration["BASE_DB"] = db.ConnectionString;
            b.WebHost.UseTestServer();
        });
        await SkeletonHost.StartAsync(app);
        var user = Guid.NewGuid();
        await db.ExecAsync("insert into sk_sessions values (sha256(convert_to($1, 'UTF8')), $2, 'Test Person', 'member', 'de')", Member, user);
        await db.ExecAsync("insert into sk_sessions values (sha256(convert_to($1, 'UTF8')), $2, 'Test Viewer', 'viewer', 'en')", Viewer, Guid.NewGuid());
        await db.ExecAsync(
            "insert into sk_items (id, user_id, title, note, done, created_at) select gen_random_uuid(), $1, 'Item ' || g, 'Note <' || g || '>', g % 3 = 0, now() - g * interval '1 minute' from generate_series(1, 10000) g", user);
        return (app, app.GetTestClient());
    }

    private static HttpRequestMessage Get(string url, string? token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null) req.Headers.Add("Cookie", "session=" + token);
        return req;
    }

    [Fact]
    public async Task The_list_page_keeps_its_budgets_with_10000_rows()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (app, client) = await StartAsync(db);
        await using var _ = app;

        var response = await client.SendAsync(Get("/", Member));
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
        var second = await client.SendAsync(Get("/" + next, Member));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.StartsWith("calls=1, trips=2, statements=2, ", second.Headers.GetValues("X-Base-Counts").Single());
        Assert.Equal(51, Regex.Matches(await second.Content.ReadAsStringAsync(), "<tr>").Count);
    }

    [Fact]
    public async Task No_cookie_is_401_and_a_role_without_the_permission_is_403()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (app, client) = await StartAsync(db);
        await using var _ = app;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Get("/", "no-such-session"))).StatusCode);
        var viewer = await client.SendAsync(Get("/", Viewer));
        Assert.Equal(HttpStatusCode.Forbidden, viewer.StatusCode);
        Assert.DoesNotContain("<table", await viewer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Files_live_under_the_build_id_for_good_and_another_id_is_404()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (app, client) = await StartAsync(db);
        await using var _ = app;

        var html = await (await client.SendAsync(Get("/", Member))).Content.ReadAsStringAsync();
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
        var (app, _) = await StartAsync(db);
        await using var _ = app;
        var sources = (DataSources)app.Services.GetService(typeof(DataSources))!;
        var ex = await Assert.ThrowsAnyAsync<Npgsql.PostgresException>(() => sources.Read.ExecAsync("insert into sk_sessions values ('\\x00', gen_random_uuid(), 'x', 'x', 'de')", CancellationToken.None));
        Assert.Equal("25006", ex.SqlState); // read_only_sql_transaction
    }
}
