using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>Details folded open under a row (<c>TablePanel.Under</c>, decision 882): the row and its details as the server writes them, the chevron, and that a table without the opt-in is written as before.</summary>
public class TableUnderTests
{
    private sealed record R(Guid Id, string Name);

    private static Guid G(int n) => new($"00000000-0000-7000-8000-{n:000000000000}");

    private static readonly R A = new(G(1), "alpha"), B = new(G(2), "beta <&>");

    private static readonly Column<R>[] Columns = [new("c.name", static (ref Html h, R r) => h.Text(r.Name))];

    private static TextSet Texts => HtmlWriterTests.Texts(("c.name", "Name"), ("t.empty", "Nothing"), ("table.actions", "Actions"), ("table.details", "Show the details"), ("table.active", "Active"), ("table.columns", "Columns"));

    private static string Render(IComponent c)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts, "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static TablePanel<R> Panel(string? open, string page = "/words") => new("/words/", "/details", static r => r.Id)
    {
        IsOpen = r => r.Id.ToString() == open,
        Under = new TableUnder<R>(page, static (ref Html h, R r) => h.Text("about " + r.Name)),
    };

    private static string Under(string? open, string page = "/words") => Render(new Table<R>([A, B], Columns, "t.empty") { Panel = Panel(open, page) });

    [Fact]
    public void Without_the_opt_in_a_table_with_a_side_panel_is_written_as_before()
    {
        var html = Render(new Table<R>([A], Columns, "t.empty") { Panel = new TablePanel<R>("/words/", "/details", static r => r.Id) });
        Assert.Equal("<b-table class=\"panel table-panel rowlink has-panel\"><div class=\"table-wrap\"><table class=\"table rich\"><thead><tr><th class=\"c-title\" scope=\"col\">Name</th></tr></thead><tbody>"
            + "<tr class=\"t-row\" data-panel=\"/words/" + A.Id + "/details\" data-id=\"" + A.Id + "\"><td class=\"c-title\"><div class=\"t-name\"><span class=\"t-text\">alpha</span></div></td></tr></tbody></table></div></b-table>", html);
    }

    [Fact]
    public void Closed_rows_have_a_chevron_link_to_the_page_with_the_panel_and_no_details()
    {
        var html = Under(null);
        Assert.Contains("class=\"panel table-panel rowlink has-under\"", html);
        Assert.DoesNotContain("has-panel", html);
        Assert.Contains("<th class=\"c-under\" scope=\"col\"><span class=\"sr-only\">Show the details</span></th>", html);
        Assert.Equal(2, Count(html, "<td class=\"c-under\"><a class=\"t-under-btn\""));
        Assert.Contains("href=\"/words?panel=" + A.Id + "\" aria-expanded=\"false\" aria-label=\"Show the details\"", html);
        Assert.DoesNotContain("aria-controls", html);                       // nothing to control yet
        Assert.DoesNotContain("t-under\"", html);
        Assert.DoesNotContain("about ", html);
    }

    [Fact]
    public void The_server_writes_the_open_row_under_its_row_with_the_aria_states_and_the_details_encoded()
    {
        var html = Under(B.Id.ToString(), "/words?q=a");
        Assert.Contains("<tr class=\"t-row opened\"", html);
        Assert.Contains("href=\"/words?q=a\" aria-expanded=\"true\" aria-controls=\"u-" + B.Id + "\"", html);                 // the open chevron leads back
        Assert.Contains("href=\"/words?q=a&amp;panel=" + A.Id + "\" aria-expanded=\"false\"", html);                          // the other keeps the page's query
        Assert.Contains("</a></td></tr><tr class=\"t-under\" id=\"u-" + B.Id + "\"><td colspan=\"2\"><div class=\"t-under-body\">about beta &lt;&amp;&gt;</div></td></tr><tr class=\"t-under-gap\" hidden></tr></tbody>", html);
        Assert.Equal(1, Count(html, "class=\"t-under\""));
    }

    [Fact]
    public void The_details_span_every_column_the_person_has_not_hidden_also_beyond_nine()
    {
        Column<R>[] many = [.. Enumerable.Range(0, 12).Select(i => new Column<R>("c.name", static (ref Html h, R r) => h.Text(r.Name)) { From = i % 2 == 0 ? ColumnFrom.L : ColumnFrom.Always })];
        var html = Render(new Table<R>(new TableGroups<R>([new TableGroup<R>("g", [A])]), many, "t.empty") { Panel = Panel(A.Id.ToString()) });
        Assert.Contains("<td colspan=\"13\"><div class=\"t-under-body\">", html);
        Assert.Contains("class=\"c-gname\" colspan=\"7\"", html);       // the group head: 13 less the chevron and the 5 folding columns after the title
        many[1] = many[1] with { Hidden = true };
        Assert.Contains("<td colspan=\"12\"><div class=\"t-under-body\">", Render(new Table<R>([A], many, "t.empty") { Panel = Panel(A.Id.ToString()) }));
    }

    [Fact]
    public void An_id_that_is_not_on_the_page_opens_nothing()
    {
        var html = Under(G(99).ToString());
        Assert.Equal(Under(null), html);
    }

    [Fact]
    public void A_row_without_a_panel_has_no_chevron_and_never_opens_and_a_group_head_keeps_the_column()
    {
        var panel = Panel(B.Id.ToString()) with { Has = static r => r.Name == "alpha" };
        var html = Render(new Table<R>(new TableGroups<R>([new TableGroup<R>("g", [A, B])]), Columns, "t.empty") { Panel = panel });
        Assert.Equal(1, Count(html, "class=\"t-under-btn\""));
        Assert.Equal(0, Count(html, "class=\"t-under\""));
        Assert.Contains("<td class=\"c-under\"></td></tr><tr class=\"t-row\"", html);        // the group head's empty cell of the column
    }

    [Fact]
    public async Task The_catalogue_part_answers_the_details_alone_and_the_page_writes_them_under_the_row_it_names()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");
        var id = "00000000-0000-7000-8000-000000000012";

        var request = kit.Get("/base/catalog/under/" + id, viewer.Token);
        request.Headers.Add(Part.Marker, "1");
        var part = await StartAppKit.Html(await kit.Client.SendAsync(request));
        Assert.StartsWith("<dl class=\"facts\">", part);
        Assert.Contains("192.0.2.11:3000", part);

        var page = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog?only=table-with-details-under-the-row&panel=" + id, viewer.Token)));
        Assert.Contains("<tr class=\"t-under\" id=\"u-" + id + "\">", page);
    }

    [Fact]
    public void A_table_folds_open_with_Detail_or_with_Under_not_both()
    {
        var table = new Table<R>([A], Columns, "t.empty") { Panel = Panel(null), Detail = static (ref Html h, R r) => h.Text(r.Name) };
        Assert.Throws<ArgumentException>(() => Render(table));
    }
}
