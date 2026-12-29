using Base.Ui;

namespace Base.Tests;

/// <summary>The filter bar: every link keeps the other parts of the address, each kind of filter writes its control and its address, and the start app's list answers each filter.</summary>
public class FilterBarTests
{
    private static TextSet Texts => HtmlWriterTests.Texts(("s", "Search"), ("datepicker.any", "any"), ("f.state", "State"), ("f.open", "Open"), ("f.all", "All"), ("f.due", "Due"), ("f.only", "Only due"), ("f.cr", "Created"), ("f.wk", "This week"),
        ("filterbar.title", "Filter"), ("filterbar.apply", "Apply"), ("filterbar.clear", "Clear {name}"), ("filterbar.from", "From {v}"), ("filterbar.until", "Until {v}"), ("filterbar.range_from", "From"), ("filterbar.range_to", "To"),
        ("toolbar.active", "Active"), ("toolbar.remove", "Remove {name}"), ("common.search", "Search"), ("common.close", "Close"), ("common.back", "Back"), ("dropdown.search", "Search"), ("dropdown.nothing", "Nothing"), ("dropdown.any", "any"), ("dropdown.chosen", "{n} chosen"), ("datepicker.prev", "Previous month"), ("datepicker.next", "Next month"), ("datepicker.clear", "Clear"), ("datepicker.empty", "Choose a date"), ("c.name", "Name"), ("t.empty", "Nothing yet"), ("table.resize", "Resize"), ("table.no_matches", "No matches"), ("table.reset_filters", "Reset filters"));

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

    private static FilterBar Bar(FilterItem[] filters, string q = "") =>
        new("s", "/", filters) { SearchValue = q, Keep = [("sort", "title"), ("dir", "asc")] };

    private sealed record Row(string Name);

    private static readonly Column<Row>[] NameColumn = [new("c.name", static (ref Html h, Row r) => h.Text(r.Name))];

    [Fact]
    public Task The_search_is_sent_with_Enter_only_never_while_typing() => NodeRun.Test("filter-bar.test.mjs", TestContext.Current.CancellationToken, "FilterBar/FilterBar.js", "Script/dom.js");

    [Fact]
    public void A_filter_that_finds_nothing_keeps_the_strip_and_the_header_and_offers_the_way_back_in_the_body()
    {
        var html = Render(new Table<Row>([], NameColumn, "t.empty") { Explorer = true, Head = Bar(Filters(state: "open"), q: "zz") });
        Assert.Contains("class=\"fbar\"", html);                         // the strip stays
        Assert.Contains("<th", html);                                    // the header stays
        Assert.Contains("No matches", html);
        Assert.Contains("class=\"btn go\" href=\"/?sort=title&amp;dir=asc\"", html);      // the address without search and filters, the sort kept
        Assert.Contains("Reset filters", html);
        Assert.DoesNotContain("Nothing yet", html);
        Assert.True(html.IndexOf("fbar", StringComparison.Ordinal) < html.IndexOf("<th", StringComparison.Ordinal) && html.IndexOf("<th", StringComparison.Ordinal) < html.IndexOf("No matches", StringComparison.Ordinal));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "Reset filters"));   // the words and the button only in the body; the strip has no reset
        var strip = html[..html.IndexOf("<table", StringComparison.Ordinal)];
        Assert.DoesNotContain("Reset filters", strip);
    }

    [Fact]
    public void A_list_that_is_empty_with_no_filter_keeps_its_empty_state()
    {
        var html = Render(new Table<Row>([], NameColumn, "t.empty") { Explorer = true, Head = Bar(Filters()) });
        Assert.Contains("Nothing yet", html);
        Assert.DoesNotContain("No matches", html);
        Assert.DoesNotContain("<th", html);
    }

    [Fact]
    public void With_KeyWord_the_bar_carries_its_class_and_stylesheet_and_nothing_else_changes()
    {
        var plain = Render(Bar(Filters()));
        var uses = new PageUses();
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts, "form-token", null, uses);
        new FilterBar("s", "/", Filters()) { Keep = [("sort", "title"), ("dir", "asc")], KeyWord = true }.Write(ref h);
        var html = System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.Contains("c/FilterKeyWord.css", uses.Files);
        Assert.Equal(plain.Replace("<div class=\"fbar\">", "<div class=\"fbar key-word\">"), html);
    }

    [Fact]
    public void With_PhoneOnAsk_the_bar_says_so_asks_at_its_search_and_is_kept_while_something_is_on()
    {
        var quiet = Render(new FilterBar("s", "/", []) { PhoneOnAsk = true });
        Assert.StartsWith("<div class=\"fbar on-ask\"><form class=\"fb-form\" method=\"get\" action=\"/#list-bar-search\"", quiet);
        Assert.StartsWith("<div class=\"fbar on-ask kept\">", Render(new FilterBar("s", "/", []) { PhoneOnAsk = true, SearchValue = "a" }));
        Assert.StartsWith("<div class=\"fbar on-ask kept\">", Render(new FilterBar("s", "/", Filters(state: "open")) { PhoneOnAsk = true }));
        Assert.DoesNotContain("on-ask", Render(new FilterBar("s", "/", []) { PhoneOnAsk = true, HasSearch = false }));
        Assert.DoesNotContain("#list-bar-search", Render(Bar(Filters())));
    }

    [Fact]
    public void There_is_one_look_and_the_search_is_written_inside_the_row_before_the_filters()
    {
        var html = Render(Bar(Filters(), q: "abc"));
        Assert.Contains("class=\"fbar\"", html);
        Assert.DoesNotContain("fb-1", html);
        Assert.DoesNotContain("fb-2", html);
        Assert.DoesNotContain("fb-3", html);
        Assert.DoesNotContain("fb-top", html);
        var row = html.IndexOf("class=\"fb-row\"", StringComparison.Ordinal);
        var search = html.IndexOf("type=\"search\"", StringComparison.Ordinal);
        var first = html.IndexOf("id=\"fb-state\"", StringComparison.Ordinal);
        var apply = html.IndexOf("class=\"fb-actions\"", row, StringComparison.Ordinal);
        Assert.True(row >= 0 && row < search && search < first && first < apply, "the row holds the search, then the filters, then the actions");
        Assert.Contains("class=\"fb-search\"", html);
    }

    [Fact]
    public void The_strip_and_the_sheet_say_what_each_control_is_inside_it()
    {
        var html = Render(Bar(Filters()));
        var strip = html[..html.IndexOf("filter-sheet", html.IndexOf("class=\"fb-chips\"", StringComparison.Ordinal), StringComparison.Ordinal)];
        Assert.DoesNotContain("field-label", strip);                      // no label text above the search
        Assert.Contains("class=\"in-label\"", strip);                     // the real label stays for a screen reader
        Assert.Contains("class=\"fb-sign\"", strip);                       // the field says itself with its symbol
        var sheet = html[strip.Length..];
        Assert.Contains("class=\"in-label\"", sheet);                  // the phone's sheet says the same words
        Assert.Contains("class=\"fb-sign\"", sheet);
    }

    [Fact]
    public void The_bar_is_a_get_form_with_an_apply_button_for_no_script_for_no_script()
    {
        var html = Render(Bar(Filters()));
        Assert.Contains("method=\"get\"", html);
        Assert.Contains("type=\"submit\"", html);      // without script the form still has its button
    }

    [Fact]
    public void An_active_control_has_its_own_x_and_the_tick_box_and_a_bar_without_filters_have_none()
    {
        Assert.DoesNotContain("fb-reset", Render(Bar(Filters(state: "open"))));
        Assert.DoesNotContain("Reset filters", Render(Bar(Filters(state: "open"))));
        Assert.DoesNotContain("fb-x", Render(Bar(Filters())));
        Assert.DoesNotContain("fb-x", Render(Bar(Filters(only: true))));     // the tick box has no x
        Assert.Contains("aria-label=\"Clear State\"", Render(Bar(Filters(state: "open"))));
        Assert.Contains("aria-label=\"Clear Due\"", Render(Bar(Filters(from: "2026-12-01"))));
        Assert.Contains("class=\"fb-x\" href=\"/?sort=title&amp;dir=asc&amp;state=all\"", Render(Bar(Filters(), q: "x")));     // the search's x: the address without the search
    }

    [Fact]
    public void An_active_filter_shows_its_value_and_an_x_that_drops_only_it_and_keeps_the_rest()
    {
        var html = Render(Bar(Filters(state: "open", from: "2026-12-01", only: true), q: "a b"));
        Assert.Contains("<span class=\"sr-only\">State: Open</span><span aria-hidden=\"true\">Open</span>", html);
        Assert.Contains("<span class=\"sr-only\">Due: 01.12.2026 – …</span><span aria-hidden=\"true\">01.12.2026 – …</span>", html);      // the chip says what the field says
        // the x of the state filter: the address without it (the neutral value is written), the search, the sort and the other filters stay
        Assert.Contains("href=\"/?sort=title&amp;dir=asc&amp;q=a%20b&amp;state=all&amp;due_from=2026-12-01&amp;due=1\"", html);
    }

    [Fact]
    public void Every_kind_of_filter_writes_its_control_and_its_pairs_in_the_address()
    {
        var html = Render(Bar(Filters()));
        Assert.Contains("<select class=\"select\" id=\"fb-state\" name=\"state\"", html);
        Assert.Contains("name=\"due_from\"", html);
        Assert.Contains("name=\"due_to\"", html);
        Assert.Contains("type=\"date\"", html);
        Assert.Contains("name=\"due\" value=\"1\"", html);
        Assert.Contains("<select class=\"select\" id=\"fb-created\" name=\"created\" multiple", html);
        Assert.Contains("<option value=\"week\" data-n=\"0\">This week</option>", html);
        Assert.Contains("method=\"get\"", html);
        var chosen = Render(Bar(Filters(week: true, to: "2026-12-31")));
        Assert.Contains("title=\"Due: … – 31.12.2026\"", chosen);
        Assert.Contains("title=\"Created: This week\"", chosen);
    }

    [Fact]
    public void Created_is_one_multi_select_dropdown_that_posts_the_same_name_once_per_tick()
    {
        var two = FilterItem.Multi("created", "f.cr", [new("week", "f.wk", true), new("month", "f.wk", true), new("older", "f.wk", false)]);
        var html = Render(Bar([two]));
        Assert.Contains("<b-dropdown class=\"dd\"", html);
        Assert.Contains("data-fit=\"16\"", html);
        Assert.Contains("name=\"created\" multiple", html);
        Assert.Contains("<option value=\"week\" selected data-n=", html);
        Assert.Contains("<option value=\"month\" selected data-n=", html);
        Assert.DoesNotContain("<option value=\"older\" selected", html);
        Assert.DoesNotContain("type=\"checkbox\" name=\"created\"", html);
        Assert.True(two.Active);
    }

    private static Choice[] Many(int n) => [.. Enumerable.Range(1, n).Select(i => new Choice("v" + i, "f.wk", Text: "Option " + i))];

    [Fact]
    public void A_select_filter_can_be_several_choices_chosen_ones_first_and_works_as_a_plain_multiple_select_without_script()
    {
        var item = FilterItem.Multi("state", "f.state", [new("open", "f.open"), new("done", "f.all"), new("late", "f.wk")], ["done", "late"]);
        Assert.True(item.Active);
        var html = Render(Bar([item]));
        var select = html[html.IndexOf("<select", StringComparison.Ordinal)..html.IndexOf("</select>", StringComparison.Ordinal)];
        Assert.Contains("name=\"state\" multiple", select);                       // the native select multiple is the value of the form: one pair per chosen value in the address
        Assert.True(select.IndexOf("value=\"done\" selected", StringComparison.Ordinal) < select.IndexOf("value=\"late\" selected", StringComparison.Ordinal));
        Assert.True(select.IndexOf("value=\"late\" selected", StringComparison.Ordinal) < select.IndexOf("value=\"open\"", StringComparison.Ordinal), "the chosen options stand first");
        Assert.Contains("title=\"State: All, This week\"", html);                              // the strip says what is chosen
        Assert.Contains("href=\"/?sort=title&amp;dir=asc\"", html);                  // its x is the address without it
        Assert.Contains("href=\"/?state=done&amp;state=late\"", Render(new FilterBar("s", "/", [item, FilterItem.Range("due_from", "due_to", "f.due", "2026-12-01", "")])));   // the other filters' links repeat the parameter
    }

    [Fact]
    public void A_list_of_several_choices_has_a_search_field_from_eight_options_on()
    {
        Assert.DoesNotContain("data-search ", Render(Bar([FilterItem.Multi("s", "f.state", Many(7), [])])));
        Assert.Contains("data-search ", Render(Bar([FilterItem.Multi("s", "f.state", Many(8), [])])));
    }

    [Fact]
    public void The_opened_list_is_a_popover_written_inside_the_dialog_the_field_stands_in()
    {
        var script = File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", "Dropdown", "Dropdown.js"]));
        Assert.Contains("this.closest('dialog') || document.body", script);       // a modal dialog makes the rest of the page inert and covers it: the list must stand in it
        Assert.Contains("showPopover", script);                                    // the top layer: nothing cuts it
        Assert.Contains("class: 'dd-input'", script);                              // the search field is no bare input, so the page's field look does not draw a second ring in it
    }

    [Fact]
    public void The_row_has_the_phone_modes_button_with_the_count_and_a_sheet_and_no_pills_or_panel()
    {
        var html = Render(Bar(Filters(only: true, week: true)));
        Assert.Contains("fb-open", html);
        Assert.Contains("href=\"#filter-sheet\"", html);
        Assert.Contains("class=\"list-bar-count\">2<", html);
        Assert.Contains("class=\"fb-row\"", html);
        Assert.Contains("id=\"fbs-state\"", html);                  // the same controls stand in the sheet
        Assert.DoesNotContain("fb-pill", html);
        Assert.DoesNotContain("side-panel", html);
        Assert.DoesNotContain("panel=filter", html);
        Assert.DoesNotContain("fb-open-side", html);
    }

    [Fact]
    public void The_due_range_is_one_label_above_ONE_range_field_with_the_two_ISO_names()
    {
        var html = Render(Bar(Filters(from: "2026-12-01")));
        var at = html.IndexOf("<b-date class=\"bd\" data-icons", StringComparison.Ordinal);
        var range = html[(at - 120)..html.IndexOf("</b-date>", at, StringComparison.Ordinal)];
        Assert.Contains("data-range", range);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(range, "<label"));          // one visible label for the whole field
        Assert.Contains("name=\"due_from\"", range);
        Assert.Contains("name=\"due_to\"", range);
        Assert.Contains("value=\"2026-12-01\"", range);
        Assert.Contains("type=\"date\"", range);                    // without script the two native date fields stay
        Assert.DoesNotContain("fb-range-pair", html);
    }

    [Fact]
    public void The_dropdowns_and_the_date_field_are_written_finished_so_nothing_changes_when_the_script_starts()
    {
        var html = Render(Bar(Filters(state: "open", from: "2026-12-01", to: "2026-12-09", week: true)));
        Assert.Contains("<button class=\"dd-button\" type=\"button\" title=\"State: Open\" aria-label=\"State: Open\"><span class=\"fb-sign\">", html);
        Assert.Contains("<span class=\"dd-value\"><span class=\"dd-v\">Open</span></span>", html);
        Assert.Contains("<span class=\"bd-value\">1.–9.12.2026</span>", html);       // the test reads German: a day as 19.12.2026, as DatePicker.js writes it
        Assert.Contains("<span class=\"dd-v\">This week</span>", html);
        Assert.DoesNotContain("data-prefix", html);
        Assert.DoesNotContain("data-auto", html);
    }

    [Theory]
    [InlineData(FilterKind.Range, "from", "calendar")]
    [InlineData(FilterKind.Toggle, "person", "check")]
    [InlineData(FilterKind.Multi, "person", "user")]
    [InlineData(FilterKind.Select, "Assignee", "user")]
    [InlineData(FilterKind.Select, "month", "calendar")]
    [InlineData(FilterKind.Multi, "created", "calendar")]
    [InlineData(FilterKind.Multi, "area", "list")]
    [InlineData(FilterKind.Select, "state", "list")]
    public void A_filter_without_a_symbol_of_its_own_gets_one_by_what_it_is(FilterKind kind, string name, string icon)
    {
        var item = kind switch
        {
            FilterKind.Range => FilterItem.Range(name, name + "_to", "f.due", "", ""),
            FilterKind.Toggle => FilterItem.Toggle(name, "f.only", false),
            FilterKind.Multi => FilterItem.Multi(name, "f.cr", []),
            _ => FilterItem.Select(name, "f.state", [], ""),
        };
        Assert.Equal(icon, item.IconName);
        Assert.Equal(Ic.MapPin, item.Sign(Ic.MapPin).IconName);      // the page's own symbol wins
    }

    private static string Button(string html) => System.Text.RegularExpressions.Regex.Match(html, "<button class=\"(dd|input bd)-button\".*?</button>").Value;

    [Theory]
    [InlineData(0, "none\"><span class=\"dd-v\">Created</span></span>", "Created")]
    [InlineData(1, "\"><span class=\"dd-v\">Mia</span></span>", "Created: Mia")]
    [InlineData(2, "\"><span class=\"dd-v\">Mia, Ben</span></span>", "Created: Mia, Ben")]
    [InlineData(6, "\"><span class=\"dd-v\">Mia, Ben</span><span class=\"dd-n\">, +4</span></span>", "Created: Mia, Ben, Lea, Tom, Ida, Max")]
    public void A_field_says_its_symbol_and_the_chosen_names_and_its_own_name_while_nothing_is_chosen(int count, string value, string said)
    {
        string[] names = ["Mia", "Ben", "Lea", "Tom", "Ida", "Max"];
        var item = FilterItem.Multi("person", "f.cr", [.. names.Select((n, i) => new CheckRow(n, null, i < count, Text: n))]);
        var button = Button(Render(Bar([item])));
        Assert.Contains("title=\"" + said + "\" aria-label=\"" + said + "\"", button);
        Assert.Contains("class=\"fb-sign\"", button);
        Assert.Contains("#user", button);
        Assert.Contains("<span class=\"dd-value" + (value.StartsWith("none", StringComparison.Ordinal) ? " " : "") + value, button);
        Assert.DoesNotContain("any", button);
    }

    [Fact]
    public void A_range_and_a_single_choice_without_a_value_say_their_name()
    {
        var html = Render(Bar(Filters()[..2]));
        Assert.Contains("<span class=\"dd-v\">State</span>", html);
        Assert.Contains("title=\"Due\" aria-label=\"Due\"", html);
        Assert.Contains("<span class=\"bd-value none\">Due</span>", html);
    }

    [Fact]
    public void A_long_period_is_written_whole_in_the_field_and_the_chip()
    {
        var html = Render(Bar(Filters(from: "2026-12-01", to: "2027-01-31")));
        Assert.Contains("<span class=\"bd-value\">01.12.2026 – 31.01.2027</span>", html);
        Assert.Contains("aria-hidden=\"true\">01.12.2026 – 31.01.2027</span>", html);
        Assert.DoesNotContain("…", Button(html[html.IndexOf("<b-date", StringComparison.Ordinal)..]));
    }

    [Fact]
    public void A_name_from_the_data_is_escaped_in_the_field_the_title_and_the_chip()
    {
        var item = FilterItem.Multi("person", "f.cr", [new CheckRow("a", null, true, Text: "<i>\"Mia\"</i>")]);
        var html = Render(Bar([item]));
        Assert.DoesNotContain("<i>", html);
        Assert.Contains("title=\"Created: &lt;i&gt;", html);
        Assert.Contains("<span class=\"dd-v\">&lt;i&gt;", html);
    }

    [Fact]
    public void The_filters_that_do_not_fit_the_bar_hide_from_the_end_and_the_key_and_their_chips_come_with_them()
    {
        var html = Render(Bar(Filters(week: true)));
        var row = html[..html.IndexOf("class=\"fb-chips\"", StringComparison.Ordinal)];
        var hidden = System.Text.RegularExpressions.Regex.Matches(row, "class=\"fb-[fc] fbn-(\\d+)\"").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
        Assert.True(hidden.Length >= 3);
        Assert.Equal(hidden.Order(), hidden);                                   // never a later one in the line while an earlier one hides
        Assert.Contains("fb-open fbk-" + hidden[^1], row);                      // the key shows as soon as the last one does not fit
        Assert.Contains("class=\"fb-at fbn-" + hidden[^1], html);               // the chip of the last filter shows when its field hides
        var css = File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", "FilterBar", "FilterBar.css"]));
        foreach (var step in Enumerable.Range(11, 23).Select(i => i * 4)) Assert.Contains(".fbn-" + step, css);
        Assert.DoesNotContain("fbn-", html[html.IndexOf("class=\"fb-stack\"", StringComparison.Ordinal)..]);      // the sheet holds them all
    }

    [Theory]
    [InlineData(new[] { "Open", "Done" }, "Open, Done")]
    [InlineData(new[] { "Open", "Waiting for reply", "Done" }, "Open +2")]
    [InlineData(new[] { "A very long name of a choice", "Done" }, "2 chosen")]
    public void Several_chosen_names_are_shortened_by_their_length_the_same_on_server_and_in_the_script(string[] names, string expected) =>
        Assert.Equal(expected, FormSelect.ChosenText(names, "any", "{n} chosen"));

    [Fact]
    public void A_bar_with_only_a_search_has_no_apply_and_no_filter_key()
    {
        var search = Render(Bar([]));
        Assert.DoesNotContain("fb-open", search);
        Assert.DoesNotContain("type=\"submit\"", search);
        Assert.DoesNotContain("filter-sheet", search);
        Assert.Contains("type=\"search\"", search);
        var alone = Render(new FilterBar("s", "/", Filters()) { HasSearch = false });
        Assert.DoesNotContain("type=\"search\"", alone);
        Assert.Contains("fb-open", alone);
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
        Assert.True(Has(await List("/?state=open&state=done"), "Alpha", "Beta", "Gamma"));          // several choices of one filter: both values
        Assert.True(Has(await List("/?state=done&state=open&due=1"), "Alpha", "Gamma"));
        Assert.True(Has(await List("/?state=all&due=1"), "Alpha", "Gamma"));
        Assert.True(Has(await List("/?state=all&due_from=2026-12-15"), "Gamma"));
        Assert.True(Has(await List("/?state=all&due_to=2026-12-15"), "Alpha"));
        Assert.True(Has(await List("/?state=all&created=older"), "Beta", "Gamma"));
        Assert.True(Has(await List("/?state=all&created=week&created=older"), "Alpha", "Beta", "Gamma"));
        Assert.True(Has(await List("/?state=all&created=nonsense"), "Alpha", "Beta", "Gamma"));        // a value the list does not offer filters nothing
    }

    [Fact]
    public async Task The_start_app_has_no_filter_switch()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var kit = await StartAppKit.StartAsync(db);
        await using var _ = kit;
        var me = await kit.AddPersonAsync("Test Person", "member", "en");
        await db.ExecAsync("insert into sk_items (id, user_id, title, note, done, created_at, due) values (gen_random_uuid(), $1, 'Alpha', '', false, now(), null)", me.Id);
        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/?filter=3", me.Token)));
        Assert.Contains("class=\"fbar\"", html);
        Assert.DoesNotContain("filter=2", html);
        Assert.DoesNotContain("fb-3", html);
    }

    [Fact]
    public void A_strip_gives_the_phones_bar_one_key_with_the_number_of_active_filters_and_a_plain_bar_stays_as_it_was()
    {
        var strip = new FilterBar("s", "/", Filters(state: "open", week: true)) { Strip = true };
        var html = Render(strip);
        Assert.Contains("class=\"fbar strip\"", html);
        var key = Assert.Single(strip.PhoneKeys().Filters);
        Assert.Equal("#filter-sheet", key.Href);
        Assert.Contains("id=\"filter-sheet\"", html);
        Assert.Equal(2, key.Count);
        Assert.Empty(new FilterBar("s", "/", []) { Strip = true }.PhoneKeys().Filters);
        Assert.Contains("class=\"fbar\"", Render(Bar(Filters())));
    }

    [Fact]
    public void Tabs_beside_the_title_are_in_the_head_right_after_it()
    {
        var html = Render(new PageHead(null, "Today", null, null, null, []) { Tabs = new Text("TABS") });
        Assert.Contains("class=\"page-head with-tabs\"", html);
        Assert.Contains("</h1></div><div class=\"page-actions page-tabs\">TABS</div>", html);
        Assert.DoesNotContain("page-tabs", Render(new PageHead(null, "Today", null, null, null, [])));
    }
}
