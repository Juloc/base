using System.Net;
using System.Text.RegularExpressions;
using Base.Data;
using Base.Ui;

namespace Base.Tests;

/// <summary>
/// The explorer table and the side panel of the start app's list (decision 421): the sort comes from a whitelist and pages on by cursor without a miss or a repeat, the bulk form keeps its token (SEC-04), and the panel of an entry
/// is the same for the page (<c>?panel=</c>) and for its part, with the permission of the list and the owner in the statement (DATA-03).
/// </summary>
public class StartAppExplorerTests
{
    [Fact]
    public void The_sort_keys_come_from_the_list_the_page_declared_and_anything_else_is_the_default()
    {
        string[] allowed = ["created", "title", "state"];
        Assert.Equal(("title", false), TableSort.Parse("title", "asc", allowed, "created", true));
        Assert.Equal(("title", true), TableSort.Parse("title", "desc", allowed, "created", true));
        Assert.Equal(("created", true), TableSort.Parse(null, null, allowed, "created", true));
        // a key that is not declared (a column of the table, a piece of SQL, another case) is the default, and so is a way that is no way
        foreach (var bad in new[] { "id", "Title", "title; drop table sk_items", "title ", "", "created_at", "' or 1=1 --", "../title" })
            Assert.Equal(("created", true), TableSort.Parse(bad, "asc", allowed, "created", true).Key is "created" ? ("created", true) : ("WRONG", false));
        Assert.Equal(("title", true), TableSort.Parse("title", "sideways", allowed, "created", true));
        Assert.Equal(("title", false), TableSort.Parse("title", "up", allowed, "created", false));
    }

    private static async Task<(StartAppKit Kit, TestPerson Member, TestPerson Other, TestPerson Viewer)> StartAsync(TestDb db)
    {
        var kit = await StartAppKit.StartAsync(db);
        return (kit, await kit.AddPersonAsync("Test Person", "member", "en"), await kit.AddPersonAsync("Test Other", "member", "en"), await kit.AddPersonAsync("Test Viewer", "viewer", "en"));
    }

    private static async Task<string> Page(StartAppKit kit, string url, TestPerson who) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, who.Token)));

    private static string Next(string html) => WebUtility.HtmlDecode(Regex.Match(html, "<a class=\"btn ghost wide\" href=\"(\\?[^\"]+)\" rel=\"next\">").Groups[1].Value);

    private static List<string> Titles(string html) => [.. Regex.Matches(html, "<td class=\"c-title\"><div class=\"t-name\"><span class=\"t-text\"><a href=\"/items/[0-9a-f-]{36}\">([^<]+)</a>").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))];

    [Fact]
    public async Task A_sorted_list_pages_on_by_cursor_with_none_missed_and_none_twice_and_a_bad_key_is_the_default()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, other, _) = await StartAsync(db);
        await using var _ = kit;
        // 120 titles that sort differently from the order they were made in, some done, and one entry of another person that must never show
        await db.ExecAsync("insert into sk_items (id, user_id, title, done) select gen_random_uuid(), $1, 'Row ' || lpad(((g * 37) % 120)::text, 3, '0'), g % 4 = 0 from generate_series(1, 120) g", member.Id);
        await db.ExecAsync("insert into sk_items (id, user_id, title) values (gen_random_uuid(), $1, 'Row 000 of the other')", other.Id);

        foreach (var (query, ascending) in new[] { ("sort=title&dir=asc", true), ("sort=title&dir=desc", false) })
        {
            var all = new List<string>();
            var html = await Page(kit, "/?" + query, member);
            for (var pages = 0; pages < 5; pages++)
            {
                all.AddRange(Titles(html));
                var next = Next(html);
                if (next.Length == 0) break;
                Assert.Contains(query, next);                                                          // the pager keeps the order
                html = await Page(kit, "/" + next, member);
            }
            Assert.Equal(120, all.Count);
            Assert.Equal(120, all.Distinct().Count());                                                 // no row twice, none missed
            Assert.Equal(ascending ? all.Order(StringComparer.Ordinal) : all.OrderDescending(StringComparer.Ordinal), all);
            Assert.DoesNotContain("of the other", string.Concat(all));
        }

        // by state: the open ones first (false before true), still without a repeat or a miss over the pages
        var byState = new List<string>();
        var stateHtml = await Page(kit, "/?sort=state&dir=asc", member);
        var doneSeen = false;
        for (var pages = 0; pages < 5; pages++)
        {
            foreach (var done in Regex.Matches(stateHtml, "<span class=\"badge (ok|accent)\">").Select(m => m.Groups[1].Value == "ok"))
            {
                if (done) doneSeen = true; else Assert.False(doneSeen, "an open entry after a done one");
            }
            byState.AddRange(Titles(stateHtml));
            var next = Next(stateHtml);
            if (next.Length == 0) break;
            stateHtml = await Page(kit, "/" + next, member);
        }
        Assert.Equal(120, byState.Count);
        Assert.Equal(120, byState.Distinct().Count());

        // a key that is no column is the plain list, in the same order as with no query; so is a cursor of another sort
        var plain = Titles(await Page(kit, "/", member));
        foreach (var bad in new[] { "sort=id", "sort=created_at", "sort=title%3Bdrop%20table%20sk_items", "sort=%27%20or%201%3D1%20--", "sort=Title" })
            Assert.Equal(plain, Titles(await Page(kit, "/?" + bad, member)));
        Assert.Equal(50, Titles(await Page(kit, "/?sort=title&after=garbage", member)).Count);        // a cursor that is none starts again
        var titleCursor = Next(await Page(kit, "/?sort=title&dir=asc", member));
        var cursorOfTitle = Regex.Match(titleCursor, "after=([A-Za-z0-9_-]+)").Groups[1].Value;
        Assert.Equal(50, Titles(await Page(kit, "/?sort=state&after=" + cursorOfTitle, member)).Count);   // the cursor of another sort is no cursor
        Assert.Equal(HttpStatusCode.OK, (await kit.Client.SendAsync(kit.Get("/?sort=state&dir=asc&after=" + cursorOfTitle, member.Token))).StatusCode);

        // the header cells are plain links in the address of the list (with the search kept), the column in order says so, and the way flips on the second press
        var sorted = await Page(kit, "/?q=Row&sort=title&dir=asc", member);
        Assert.Contains("<th class=\"c-title\" scope=\"col\" aria-sort=\"ascending\"><a class=\"t-sort\" href=\"?q=Row&amp;sort=title&amp;dir=desc\">", sorted);
        Assert.Matches("<th class=\"c-state\" scope=\"col\"><a class=\"t-sort\" href=\"\\?q=Row&amp;sort=state&amp;dir=asc\">", sorted);
    }

    [Fact]
    public async Task The_bulk_form_of_the_explorer_keeps_its_token_and_the_row_menu_is_written_once_with_no_form_of_its_own()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, _, viewer) = await StartAsync(db);
        await using var _ = kit;
        await kit.SeedItemsAsync(member.Id, 6);
        await kit.SeedItemsAsync(viewer.Id, 2);

        var html = await Page(kit, "/", member);
        // the form that holds the chosen rows carries the session's token (SEC-04), and every row's box and every button name it
        Assert.Matches("<form id=\"bulk-id\" method=\"post\" action=\"/items/bulk\"><input type=\"hidden\" name=\"_token\" value=\"[^\"]+\"></form>", html);
        Assert.Equal(6, Regex.Matches(html, "name=\"id\" value=\"[0-9a-f-]{36}\" form=\"bulk-id\"").Count);
        // ONE menu for all rows as an inert template, with the id as a mark: no id of a row in it, so a page of 50 rows holds it once (PERF-04)
        Assert.Single(Regex.Matches(html, "<template class=\"t-menu\">"));
        var template = Regex.Match(html, "<template class=\"t-menu\">.*?</template>", RegexOptions.Singleline).Value;
        Assert.Contains("href=\"/items/{id}/edit\"", template);
        Assert.DoesNotMatch("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", template);
        Assert.Equal(6, Regex.Matches(html, "<span class=\"t-more\"></span>").Count);
        // a person who may not write gets no check box, no bulk form and a menu that only opens the page
        var read = await Page(kit, "/", viewer);
        Assert.DoesNotContain("bulk-id", read);
        Assert.DoesNotContain("/edit", Regex.Match(read, "<template class=\"t-menu\">.*?</template>", RegexOptions.Singleline).Value);
    }

    [Fact]
    public async Task The_panel_of_an_entry_is_the_same_on_the_page_and_as_a_part_with_the_permission_of_the_list_and_never_shows_another_persons_entry()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member, other, viewer) = await StartAsync(db);
        await using var _ = kit;
        await db.ExecAsync("insert into sk_items (id, user_id, title, note) values ('00000000-0000-7000-8000-000000000001', $1, 'Mine <b>', 'A note'), ('00000000-0000-7000-8000-000000000002', $2, 'Theirs', 'Secret'), ('00000000-0000-7000-8000-000000000003', $3, 'Viewer entry', '')", member.Id, other.Id, viewer.Id);
        const string mine = "00000000-0000-7000-8000-000000000001", theirs = "00000000-0000-7000-8000-000000000002";

        // the page writes the panel when its address says so (what works without script): the title encoded, the row marked open, a close link that is the list without the panel
        var page = await Page(kit, "/?panel=" + mine, member);
        Assert.Contains("<aside class=\"side-panel\"", page);
        Assert.Contains("Mine &lt;b&gt;</h2>", page);
        Assert.Matches($"<tr class=\"t-row opened\" data-panel=\"/items/{mine}/panel\" data-id=\"{mine}\">", page);
        Assert.Contains("class=\"btn ghost icon-only side-panel-x\" href=\"/\"", page);
        Assert.Matches($"action=\"/items/{mine}/done\"[^>]*><input type=\"hidden\" name=\"_token\"", page);       // a form of the panel has the token (SEC-04)

        // the part answers the fragment for a click (the loader's header): the panel alone, no head and no shell, the same content
        var request = kit.Get($"/items/{mine}/panel", member.Token);
        request.Headers.Add("X-Base-Part", "1");
        var part = await kit.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, part.StatusCode);
        var fragment = await part.Content.ReadAsStringAsync();
        Assert.StartsWith("<b-panel>", fragment);
        Assert.DoesNotContain("<html", fragment);
        Assert.Contains("Mine &lt;b&gt;</h2>", fragment);
        Assert.Contains("A note", fragment);

        // another person's entry: no panel on the page, 404 for the part (DATA-03), and no word of it in either
        var foreignPage = await Page(kit, "/?panel=" + theirs, member);
        Assert.DoesNotContain("side-panel", foreignPage);
        Assert.DoesNotContain("Secret", foreignPage);
        var foreign = kit.Get($"/items/{theirs}/panel", member.Token);
        foreign.Headers.Add("X-Base-Part", "1");
        var refused = await kit.Client.SendAsync(foreign);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.DoesNotContain("Secret", await refused.Content.ReadAsStringAsync());
        Assert.DoesNotContain("side-panel", await Page(kit, "/?panel=not-an-id", member));

        // no session: the guard of the list is the guard of the part
        var anonymous = kit.Get($"/items/{mine}/panel");
        anonymous.Headers.Add("X-Base-Part", "1");
        var denied = await kit.Client.SendAsync(anonymous);
        Assert.NotEqual(HttpStatusCode.OK, denied.StatusCode);
        Assert.DoesNotContain("A note", await denied.Content.ReadAsStringAsync());

        // a person who may read and not write sees the panel of their own entry without the buttons that change it
        var readOnly = await Page(kit, "/?panel=00000000-0000-7000-8000-000000000003", viewer);
        Assert.Contains("side-panel", readOnly);
        Assert.DoesNotContain("/done", readOnly);
        Assert.DoesNotContain("/delete", readOnly);
    }
}
