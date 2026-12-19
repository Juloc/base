using Base.Ui;

namespace Base.Tests;

/// <summary>The filter bar: each look writes its class, every link keeps the other parts of the address, each kind of filter writes its control and its address, and the start app's list answers each filter.</summary>
public class FilterBarTests
{
    private static TextSet Texts => HtmlWriterTests.Texts(("s", "Search"), ("f.state", "State"), ("f.open", "Open"), ("f.all", "All"), ("f.due", "Due"), ("f.only", "Only due"), ("f.cr", "Created"), ("f.wk", "This week"),
        ("filterbar.title", "Filter"), ("filterbar.apply", "Apply"), ("filterbar.reset", "Reset"), ("filterbar.from", "From {v}"), ("filterbar.until", "Until {v}"), ("filterbar.range_from", "From"), ("filterbar.range_to", "To"),
        ("toolbar.active", "Active"), ("toolbar.remove", "Remove {name}"), ("common.search", "Search"), ("common.close", "Close"), ("common.back", "Back"), ("dropdown.search", "Search"), ("dropdown.nothing", "Nothing"), ("dropdown.any", "any"), ("dropdown.chosen", "{n} chosen"), ("datepicker.prev", "Previous month"), ("datepicker.next", "Next month"), ("datepicker.clear", "Clear"), ("datepicker.empty", "Choose a date"));

    private static string Render(IComponent c)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts, "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static FilterItem[] Filters(string state = "all", string from = "", string to = "", bool only = false, bool week = false) =>
    [
        FilterItem.Select("state", "f.state", [new("all", "f.all"), new("open", "f.open")], state, "all"),
        FilterItem.Range("due_from", "due_to", "f.due", from, to),
        FilterItem.Toggle("due", "f.only", only),
        FilterItem.Multi("created", "f.cr", [new("week", "f.wk", week)]),
    ];

    private static FilterBar Bar(int look, FilterItem[] filters, string q = "") =>
        new("s", "/", filters) { Look = look, SearchValue = q, Keep = [("sort", "title"), ("dir", "asc")], PanelOpen = look == 2 };

    [Theory]
    [InlineData(1, "fbar fb-1")]
    [InlineData(2, "fbar fb-2")]
    [InlineData(3, "fbar fb-3")]
    public void Each_look_writes_its_class(int look, string cls) => Assert.Contains("class=\"" + cls + "\"", Render(Bar(look, Filters())));

    [Fact]
    public void An_active_filter_shows_its_value_and_an_x_that_drops_only_it_and_keeps_the_rest()
    {
        var html = Render(Bar(1, Filters(state: "open", from: "2026-12-01", only: true), q: "a b"));
        Assert.Contains("State: Open", html);
        Assert.Contains("Due: From 2026-12-01", html);
        // the x of the state filter: the address without it (the neutral value is written), the search, the sort and the other filters stay
        Assert.Contains("href=\"/?sort=title&amp;dir=asc&amp;q=a%20b&amp;state=all&amp;due_from=2026-12-01&amp;due=1\"", html);
        // Reset: the kept parts and the neutral state, no search, no other filter
        Assert.Contains("href=\"/?sort=title&amp;dir=asc&amp;state=all\"", html);
    }

    [Fact]
    public void Every_kind_of_filter_writes_its_control_and_its_pairs_in_the_address()
    {
        var html = Render(Bar(3, Filters()));
        Assert.Contains("<select class=\"select\" id=\"fb-state\" name=\"state\"", html);
        Assert.Contains("name=\"due_from\"", html);
        Assert.Contains("name=\"due_to\"", html);
        Assert.Contains("type=\"date\"", html);
        Assert.Contains("name=\"due\" value=\"1\"", html);
        Assert.Contains("<select class=\"select\" id=\"fb-created\" name=\"created\" multiple", html);
        Assert.Contains("<option value=\"week\">This week</option>", html);
        Assert.Contains("method=\"get\"", html);
        var chosen = Render(Bar(2, Filters(week: true, to: "2026-12-31")));
        Assert.Contains("href=\"/?sort=title&amp;dir=asc&amp;state=all&amp;created=week&amp;panel=filter\"", Render(Bar(2, Filters(week: true, to: "2026-12-31").Where(f => f.Kind != FilterKind.Range).ToArray())));
        Assert.Contains("Due: Until 2026-12-31", chosen);
        Assert.Contains("Created: This week", chosen);
    }

    [Fact]
    public void Created_is_one_multi_select_dropdown_that_posts_the_same_name_once_per_tick()
    {
        var two = FilterItem.Multi("created", "f.cr", [new("week", "f.wk", true), new("month", "f.wk", true), new("older", "f.wk", false)]);
        var html = Render(Bar(3, [two]));
        Assert.Contains("<b-dropdown class=\"dd\"", html);
        Assert.Contains("data-any=\"any\"", html);
        Assert.Contains("data-chosen=\"{n} chosen\"", html);
        Assert.Contains("name=\"created\" multiple", html);
        Assert.Contains("<option value=\"week\" selected>", html);
        Assert.Contains("<option value=\"month\" selected>", html);
        Assert.DoesNotContain("<option value=\"older\" selected>", html);
        Assert.DoesNotContain("type=\"checkbox\" name=\"created\"", html);
        Assert.True(two.Active);
    }

    [Fact]
    public void Look_two_writes_the_button_with_the_count_a_sheet_and_the_open_panel_look_one_writes_neither()
    {
        var two = Render(Bar(2, Filters(only: true, week: true)));
        Assert.Contains("fb-open-side", two);
        Assert.Contains("href=\"#filter-sheet\"", two);
        Assert.Contains("class=\"list-bar-count\">2<", two);
        Assert.Contains("class=\"side-panel\"", two);
        Assert.Contains("name=\"panel\" value=\"filter\"", two);
        var one = Render(Bar(1, Filters()));
        Assert.DoesNotContain("side-panel", one);
        Assert.DoesNotContain("quick-sheet", one);
    }

    [Fact]
    public async Task Each_filter_of_the_start_apps_list_answers_through_the_address()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var kit = await StartAppKit.StartAsync(db);
        await using var _ = kit;
        var me = await kit.AddPersonAsync("Test Person", "member", "en");
        await db.ExecAsync("insert into sk_items (id, user_id, title, note, done, created_at, due) values " +
            "(gen_random_uuid(), $1, 'Alpha', '', false, now(), '2026-12-10'), (gen_random_uuid(), $1, 'Beta', '', true, now() - interval '400 days', null), (gen_random_uuid(), $1, 'Gamma', '', false, now() - interval '400 days', '2026-12-20')", me.Id);
        async Task<string> List(string url) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, me.Token)));
        static bool Has(string html, params string[] shown) => new[] { "Alpha", "Beta", "Gamma" }.All(t => html.Contains(">" + t + "<") == shown.Contains(t));

        Assert.True(Has(await List("/?state=all"), "Alpha", "Beta", "Gamma"));
        Assert.True(Has(await List("/?state=open"), "Alpha", "Gamma"));
        Assert.True(Has(await List("/?state=done"), "Beta"));
        Assert.True(Has(await List("/?state=all&due=1"), "Alpha", "Gamma"));
        Assert.True(Has(await List("/?state=all&due_from=2026-12-15"), "Gamma"));
        Assert.True(Has(await List("/?state=all&due_to=2026-12-15"), "Alpha"));
        Assert.True(Has(await List("/?state=all&created=older"), "Beta", "Gamma"));
        Assert.True(Has(await List("/?state=all&created=week&created=older"), "Alpha", "Beta", "Gamma"));
        Assert.True(Has(await List("/?state=all&created=nonsense"), "Alpha", "Beta", "Gamma"));        // a value the list does not offer filters nothing
    }
}
