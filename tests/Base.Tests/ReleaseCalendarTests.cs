using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>Parts a calendar stands on: the view without an end, covers in a month grid, cards in an agenda, the bar and the media card with its keys in the corners. What they decide, not how they look.</summary>
public class ReleaseCalendarTests
{
    private static readonly (string, string)[] Words =
    [
        ("l", "L"), ("none", "Nothing"), ("release.details", "Details"), ("time.allday", "all day"), ("releases.all", "Show all"), ("month.more", "+{n}"), ("month.entries.one", "{n} entry"), ("month.entries.other", "{n} entries"), ("strip.due.one", "{n} due"), ("strip.due.other", "{n} due"),
        ("rel.one", "{n} release"), ("rel.other", "{n} releases"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.cover.play", "Play {title}"), ("media.cover.request", "Request {title}"), ("media.progress", "Seen"),
        ("media.avail.have", "Here"), ("media.avail.missing", "Missing"), ("media.avail.upcoming", "Soon"), ("media.avail.requested", "Asked"), ("media.state.have", "Here"), ("media.state.missing", "Missing"), ("media.state.upcoming", "Soon"),
        ("media.state.requested", "Asked"), ("calbar.label", "Bar"), ("calbar.today", "Today"), ("calbar.previous", "Back"), ("calbar.next", "On"), ("calbar.date", "Choose"), ("calbar.view", "Views"), ("v.week", "Week"),
        .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i)), .. Enumerable.Range(0, 7).Select(i => ("day.wd." + i, "W" + i)), .. Enumerable.Range(1, 12).Select(i => ("day.mon." + i, "Month" + i)),
    ];

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(Words));
    private static int Count(string html, string pattern) => Regex.Matches(html, pattern).Count;

    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly Stretch Week = new("2026-12-21", "21–27 December 2026", "21–27 Dec", "/calendar") { Today = "2026-12-22" };
    private static MediaCard Card(string title, string id, MediaAvailability state = MediaAvailability.None) => new(title, "/t/" + id) { Id = id, Corners = true, Slim = true, Availability = state };

    [Fact]
    public void An_endless_view_names_the_parts_on_both_sides_and_a_part_only_its_own_side()
    {
        var item = new EndlessItem(Week, new Text("x"));
        var view = Render(new Endless("cal", "l", item) { Before = "/part?side=before", After = "/part?side=after" });
        Assert.Contains("<b-endless class=\"endless down\" id=\"cal\" data-axis=\"y\" data-before=\"/part?side=before\" data-after=\"/part?side=after\">", view);
        Assert.Contains("role=\"region\" aria-label=\"L\" tabindex=\"0\"", view);
        Assert.StartsWith("<div data-after=\"/part?side=after\"><section class=\"endless-item\" data-key=\"2026-12-21\"", Render(new EndlessMore(item) { After = "/part?side=after" }));
        Assert.Contains("class=\"endless-item opens\"", Render(new EndlessItem(Week, new Text("x")) { Opens = true }));
        Assert.DoesNotContain("data-before", Render(new EndlessMore(item)));
        Assert.Throws<ArgumentException>(() => Render(new Endless("a b", "l", item)));
        Assert.Contains("data-axis=\"x\"", Render(new Endless("cal", "l", item) { Sideways = true }));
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
        // a started title has the same key; its bar lies on the cover without the shade of a foot, and its words end in an ellipsis
        var started = Render(new MediaCard("Hunter", "/t/2") { Started = true, Kind = "Series", KindAsIcon = true, ProgressText = "S1 \u00b7 E5", Progress = 62, CoverHref = "/play/2" });
        Assert.Contains("class=\"media-key\"", started); Assert.Contains("class=\"media-line\"", started); Assert.DoesNotContain("media-foot", started); Assert.DoesNotContain("corners", started);
        Assert.Contains("<span class=\"media-left\">S1 \u00b7 E5</span>", started);
        Assert.Throws<InvalidOperationException>(() => Render(new MediaCard("A", "/a") { Started = true, Overlay = "x" }));
        foreach (var html in new[] { ask, play, started }) { Assert.DoesNotContain("media-plus", html); Assert.DoesNotContain("media-play\"", html); }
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

    // the views alone can stay in sight on a phone only as long as they stand beside the line of the keys, not in it
    [Fact]
    public void A_bar_of_keys_is_one_line_and_the_views_beside_it()
    {
        var html = Render(new CalendarBar("/t", "/p", "/n", "Long", "Short", null, "v.week") { Keys = true, Segments = [new NavLink("/w", "v.week", true)] });
        Assert.StartsWith("<div class=\"calbar segs keys\"", html); Assert.Contains("><div class=\"calbar-line\"><a", html);
        Assert.Contains("</div><span class=\"calbar-segs\">", html);
        Assert.Equal(1, Count(html, "calbar-segs"));
    }
}
