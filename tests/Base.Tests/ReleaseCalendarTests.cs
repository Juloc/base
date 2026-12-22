using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The parts of a calendar of releases (decision 937): the week with an hour axis, the view without an end, covers in a month, cards in an agenda and the media card with its keys in the corners. What they decide, not how they look.</summary>
public class ReleaseCalendarTests
{
    private static readonly (string, string)[] Words =
    [
        ("l", "L"), ("none", "Nothing"), ("release.details", "Details"), ("time.allday", "all day"), ("releases.all", "Show all"), ("month.more", "+{n}"), ("month.entries.one", "{n} entry"), ("month.entries.other", "{n} entries"), ("strip.due.one", "{n} due"), ("strip.due.other", "{n} due"),
        ("rel.one", "{n} release"), ("rel.other", "{n} releases"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.cover.play", "Play {title}"), ("media.cover.request", "Request {title}"),
        ("media.avail.have", "Here"), ("media.avail.missing", "Missing"), ("media.avail.upcoming", "Soon"), ("media.avail.requested", "Asked"), ("media.state.have", "Here"), ("media.state.missing", "Missing"), ("media.state.upcoming", "Soon"),
        ("media.state.requested", "Asked"), ("calbar.label", "Bar"), ("calbar.today", "Today"), ("calbar.previous", "Back"), ("calbar.next", "On"), ("calbar.date", "Choose"), ("calbar.view", "Views"), ("v.week", "Week"),
        .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i)), .. Enumerable.Range(0, 7).Select(i => ("day.wd." + i, "W" + i)), .. Enumerable.Range(1, 12).Select(i => ("day.mon." + i, "Month" + i)),
    ];

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(Words));
    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly Stretch Week = new("2026-12-21", "21–27 December 2026", "21–27 Dec", "/calendar") { Today = "2026-12-22" };
    private static MediaCard Card(string title, string id, MediaAvailability state = MediaAvailability.None) => new(title, "/t/" + id) { Id = id, Corners = true, Slim = true, Availability = state };

    private static string Days(params (int Day, Release Release)[] releases) => Render(new ReleaseWeek(Week, Monday.AddDays(1), [.. Enumerable.Range(0, 7).Select(i => new ReleaseDay(Monday.AddDays(i), [.. releases.Where(r => r.Day == i).Select(r => r.Release)]))])
        { NoneKey = "none", Now = 17 * 60 + 40 });

    [Fact]
    public void A_release_with_a_time_stands_in_its_hour_in_the_order_of_the_minutes_and_one_without_in_the_all_day_line()
    {
        var html = Days((1, new Release(Card("Later", "c-2"), 17 * 60 + 45)), (1, new Release(Card("Earlier", "c-1"), 17 * 60 + 5)), (1, new Release(Card("Some day", "c-3"))), (4, new Release(Card("Midnight", "c-4"), 23)));
        Assert.Equal(7, Count(html, "<section class=\"rw-day"));
        Assert.Equal(7 * 24, Count(html, "<div class=\"rh rh-"));                                       // every day has every hour: the rows of all days are the same
        Assert.Matches("class=\"rw-all\">(?:(?!</section>).)*Some day", html);
        Assert.Matches("rh-17 on\">(?:(?!rh-18).)*Earlier(?:(?!rh-18).)*tg-now(?:(?!rh-18).)*Later", html);  // now (17:40) stands between them
        Assert.Matches("rh-0 on\">(?:(?!rh-1\").)*Midnight", html);
        Assert.Equal(2, Count(html, "rh-\\d+ on\""));                                                   // only hours with something are open
        Assert.Equal(5, Count(html, "class=\"rw-none\""));
        Assert.DoesNotContain("style=", html);
    }

    private static ReleaseItem Item(string id, string? time = null) => new("Title " + id, "/t/" + id)
    {
        Id = id, Kind = "Film", Cat = 1, Unit = "S1", Time = time, Availability = MediaAvailability.Have, Primary = new LinkButton("/play/" + id, "v.week", ButtonKind.Primary), Heart = new MediaHeart("/like", false),
    };

    [Fact]
    public void A_plate_holds_no_other_control_and_opens_its_own_window()
    {
        var html = Render(new ReleaseWeek(Week, Monday.AddDays(1), [new ReleaseDay(Monday, [.. Enumerable.Range(1, 5).Select(i => new Release(new ReleasePlate(Item("p-" + i))))])]) { NoneKey = "none", Plates = true });
        Assert.Contains(">+2</label>", html);                                                           // three of them stand in the all-day line
        Assert.Matches("<button class=\"rl-plate cat-1\" type=\"button\" popovertarget=\"w-p-1\"[^>]*>(?:(?!<form|<a ).)*?</button><div class=\"rl-window\" id=\"w-p-1\" popover=\"auto\" role=\"dialog\"", html);
        Assert.Contains("data-swap=\"p-1\"", html); Assert.Contains("href=\"/play/p-1\"", html); Assert.Contains("href=\"/t/p-1\"", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void The_shelf_and_the_programme_show_each_day_and_mark_today()
    {
        var shelf = Render(new ReleaseShelf(Week, Monday.AddDays(1), [new(Monday, [("17:30", Card("A", "c-1")), (null, Card("B", "c-2"))]), new(Monday.AddDays(1), [])]) { NoneKey = "none" });
        Assert.Contains("<section class=\"shelf-day today\" id=\"d-2026-12-22\"", shelf); Assert.Equal(1, Count(shelf, "class=\"shelf-time\"")); Assert.Equal(2, Count(shelf, "class=\"shelf-card\"")); Assert.Equal(1, Count(shelf, "class=\"shelf-none\"")); Assert.Equal(1, Count(shelf, "data-long="));
        var program = Render(new ReleaseProgram(Monday.AddDays(1), [new(Monday, []), new(Monday.AddDays(1), [Item("t-1", "17:30")])]) { NoneKey = "none" });
        Assert.Contains("<section class=\"prog-day none\"", program); Assert.Contains("<section class=\"prog-day today\"", program); Assert.Contains("rl-tile no-wide", program); Assert.Contains("<b class=\"rl-tile-time\">17:30</b>", program);
        Assert.DoesNotContain("style=", shelf + program);
    }

    [Fact]
    public void A_day_with_many_releases_without_a_time_says_how_many_more_there_are()
    {
        var html = Days([.. Enumerable.Range(1, 5).Select(i => (2, new Release(Card("T" + i, "c-" + i))))]);
        Assert.Contains("for=\"rw-all-open\">+3</label>", html); Assert.Contains("T5", html);
        Assert.DoesNotContain("rw-plus", Days((2, new Release(Card("A", "c-1"))), (2, new Release(Card("B", "c-2")))));
        Assert.DoesNotContain("<input", Render(ReleaseWeek.Hours));                                       // the box is outside the view: its focus must not scroll it
        Assert.Matches("type=\"checkbox\" id=\"rw-all-open\"[^>]*><div class=\"endless-view\"", Render(new Endless("cal", "l") { Lead = ReleaseWeek.OpenAll }));
    }

    [Fact]
    public void Only_the_first_day_of_a_stretch_names_it_and_each_day_has_an_address()
    {
        var html = Days();
        Assert.Equal(7, Count(html, "data-key=\"2026-12-21\""));
        Assert.Equal(1, Count(html, "data-long=\"21–27 December 2026\""));
        Assert.Equal(1, Count(html, "data-today=\"2026-12-22\""));
        Assert.Contains("id=\"d-2026-12-27\"", html);
        Assert.Contains("rh-17 on", html);                                                              // the line of now opens its hour
    }

    [Fact]
    public void An_endless_view_names_the_parts_on_both_sides_and_a_part_only_its_own_side()
    {
        var item = new EndlessItem(Week, new Text("x"));
        var view = Render(new Endless("cal", "l", item) { Before = "/part?side=before", After = "/part?side=after" });
        Assert.Contains("<b-endless class=\"endless down\" id=\"cal\" data-axis=\"y\" data-before=\"/part?side=before\" data-after=\"/part?side=after\">", view);
        Assert.Contains("role=\"region\" aria-label=\"L\" tabindex=\"0\"", view);
        Assert.StartsWith("<div data-after=\"/part?side=after\"><section class=\"endless-item\" data-key=\"2026-12-21\"", Render(new EndlessMore(item) { After = "/part?side=after" }));
        Assert.DoesNotContain("data-before", Render(new EndlessMore(item)));
        Assert.Throws<ArgumentException>(() => Render(new Endless("a b", "l", item)));
        Assert.Contains("data-axis=\"x\"", Render(new Endless("cal", "l", item) { Sideways = true, Rail = ReleaseWeek.Hours }));
    }

    [Fact]
    public void A_card_with_corners_shows_its_key_for_every_action_and_nothing_in_the_middle()
    {
        var ask = Render(new MediaCard("Bleach", "/t/1") { Corners = true, Availability = MediaAvailability.Upcoming, CoverPost = new MediaPost("/ask"), CoverKey = "media.cover.request", When = "17:30" });
        Assert.Contains("class=\"media-key\"", ask); Assert.Contains("#plus", ask); Assert.Contains("media-mark soon", ask); Assert.Contains("title=\"Request Bleach\"", ask);
        Assert.Contains("<b class=\"media-when\">17:30</b>", ask);
        var play = Render(new MediaCard("Hunter", "/t/2") { Corners = true, Availability = MediaAvailability.Have, CoverHref = "/play/2" });
        Assert.Contains("class=\"media-key\"", play); Assert.Contains("#play", play);
        Assert.Contains("media-mark gone", Render(new MediaCard("Gone", "/t/3") { Corners = true, Availability = MediaAvailability.Missing }));
        foreach (var html in new[] { ask, play }) { Assert.DoesNotContain("media-plus", html); Assert.DoesNotContain("media-play\"", html); }
        // a card without corners is as before: no key, a missing title says nothing
        var old = Render(new MediaCard("Old", "/t/4") { Availability = MediaAvailability.Missing, CoverHref = "/play/4" });
        Assert.DoesNotContain("media-key", old); Assert.DoesNotContain("media-mark", old);
    }

    [Fact]
    public void The_media_menu_of_the_top_bar_is_not_cut_off_by_its_slot() =>
        Assert.Matches(@"\.top-slot:has\(> \.media-switch\) \{[^}]*overflow: visible", Repo.Read("src", "Base.Ui", "Components", "Media", "Media.css"));

    [Fact]
    public void A_swap_card_names_itself_as_the_part_its_forms_swap()
    {
        Assert.Contains("data-swap=\"c-1\" data-swap-gone><b-swap data-parts=\"c-1\">", Render(new SwapCard(Card("A", "c-1"))));
        Assert.DoesNotContain("b-swap", Render(new SwapCard(new MediaCard("A", "/a"))));
    }

    [Fact]
    public void Covers_of_a_month_are_links_of_their_own_and_the_rest_leads_to_the_day()
    {
        var day = new MonthDay(5, [], "/day") { Covers = [new("One · S1", "/t/1", "/c/1.jpg", State: MediaAvailability.Have), new("Two", "/t/2", null), new("Three", "/t/3", null)] };
        var html = Render(new MonthGrid("l", new Period(PeriodKind.Month, new(2026, 12, 1), new(2026, 12, 31)), new(2026, 12, 22), new Dictionary<DateOnly, MonthDay> { [new(2026, 12, 22)] = day }) { DayDialog = true });
        Assert.Equal(3, Count(html, "class=\"mg-cover\""));
        Assert.Contains("href=\"/t/1\" title=\"One · S1\"", html);
        Assert.Contains("+2</a>", html);
        Assert.Equal(2, Count(html, "href=\"/day\" data-dialog"));
        Assert.Equal(1, Count(html, "class=\"media-mark have\""));
        Assert.DoesNotContain("<a class=\"mg-day\"", html);                                               // no link around links
    }

    [Fact]
    public void An_agenda_writes_cards_and_says_when_a_day_or_the_whole_is_empty()
    {
        var html = Render(new Agenda("l", Monday, [new AgendaDay(Monday, []) { NoneKey = "none" }, new AgendaDay(Monday.AddDays(1), []) { Cards = [Card("A", "c-1")], NoneKey = "none" }]) { Title = "21–27 December" });
        Assert.Contains("<h2 class=\"sm-title\">21–27 December</h2>", html); Assert.DoesNotContain("Month12", html);
        Assert.Equal(1, Count(html, "class=\"se-none\"")); Assert.Equal(1, Count(html, "class=\"se-cards\""));
        Assert.Contains("Nothing", Render(new Agenda("l", Monday, []) { NoneKey = "none" }));
    }

    [Fact]
    public void A_bar_can_have_its_views_as_words_a_plain_date_and_the_view_it_follows()
    {
        var html = Render(new CalendarBar("/t", "/p", "/n", "Long", "Short", null, "v.week", MenuItem.Link("v.week", "/w", current: true)) { For = "cal", Segments = [new NavLink("/w", "v.week", true)] });
        Assert.Contains("class=\"calbar segs\" data-for=\"cal\"", html);
        Assert.Contains("<span class=\"calbar-date\"><span class=\"calbar-long\">Long</span>", html);
        Assert.Contains("class=\"calbar-segs\"", html);
        Assert.Contains("<details", html);                                                                // the menu stays for a phone
        Assert.Contains("2 releases", Render(new WeekStrip("l", [new StripDay(new DayHead(1, 21), 2)]) { DueKey = "rel" }));
    }
}
