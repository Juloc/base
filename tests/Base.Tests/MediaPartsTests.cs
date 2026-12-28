using Base.Ui;

namespace Base.Tests;

/// <summary>The media parts (MediaCard, MediaRow, RankList, MediaHero, MediaKindBar): one link per card, real buttons with their state, escaped data, no style attribute (SEC-02), the kit's own parts reused.</summary>
public class MediaPartsTests
{
    /// <summary>The media part's CSS: Media.css and the looks of its keys and search field, which stand in the folder of the button and of the field.</summary>
    private static string MediaCss() => string.Concat(new[] { "Media/Media.css", "Media/MediaPicture.css", "Media/MediaHeart.css", "Media/Episodes.css", "Media/MediaDetails.css", "Media/TitleHead.css", "Media/MediaItems.css", "Button/MediaKeys.css", "Field/MediaSearch.css" }.Select(f => File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", .. f.Split('/')]))));

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.all", "See all"), ("media.state.have", "Available"), ("media.state.partial", "{percent} %"), ("media.state.partial_count", "{have} / {of}"), ("media.avail.partial_count", "{have} of {of} available"), ("media.state.downloading", "Downloading"), ("media.state.downloading_percent", "Downloading \u00b7 {percent} %"), ("media.state.searching", "Searching"), ("media.state.requested", "Requested"), ("media.state.requestable", "Requestable"), ("media.state.missing", "Not there"), ("media.avail.partial", "Partly available ({percent} %)"), ("media.avail.searching", "Searching"), ("langflags.audio", "{language} (audio)"), ("langflags.subtitles", "{language} (subtitles)"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.menu", "More"), ("media.select", "Choose {title}"), ("media.progress", "Progress"),
        ("media.kind.label", "Kinds"), ("media.kind.watch", "Watch"), ("media.kind.anime", "Anime"), ("media.kind.read", "Read"), ("media.kind.listen", "Listen"), ("media.kind.play", "Play"), ("t.go", "Go"),
        ("media.play", "Play"), ("media.resume", "Resume {at}"), ("media.continue", "Continue"), ("media.episode.seen", "Seen"), ("media.episode.new", "New"), ("media.episode.missing", "Missing"), ("media.preview.title", "Preview"),
        ("media.preview.trailer", "Trailer"), ("media.kinds", "Choose the medium"), ("pages.title", "Choose a page"), ("pages.at", "Page {page} of {pages}"), ("pages.of", "of {pages}"), ("pages.range", "{from} to {to} of {total}"), ("pages.number", "Page"), ("pages.go", "Go"), ("pages.before", "Page before"), ("pages.after", "Page after"), ("pages.per", "Per page"), ("media.bar.sort", "Sort"), ("media.episode.read", "Read"), ("media.more", "More"), ("media.less", "Less"), ("media.episode.unseen", "Not seen"), ("media.episode.up_to", "Up to here"), ("media.episode.about", "More about {title}"), ("media.bar.sort_by", "Sort by"), ("media.view.tiles", "Tiles"), ("media.view.list", "List"), ("media.view.size", "Size"), ("media.view.apply", "Apply"), ("media.hero.label", "Highlights"), ("media.hero.slide", "Slide {n} of {m}"), ("media.hero.show", "Show {n}"), ("media.hero.previous", "Previous"), ("media.hero.next", "Next"), ("common.close", "Close"), ("media.cover.play", "Play {title}"), ("media.avail.have", "Available"), ("media.avail.downloading", "Downloading"), ("media.avail.requested", "Requested"), ("media.avail.requestable", "Request"), ("media.avail.missing", "Not available"), ("media.row.previous", "Previous cards"), ("media.bar.label", "Lists"), ("media.bar.search", "Search everything"), ("media.bar.filter", "Filter"), ("media.bar.direction", "Reverse"), ("media.bar.view", "View"), ("t.tabs", "Tabs"), ("common.more_choices", "More"), ("t.a", "For you"), ("t.b", "Trending"), ("t.sort", "Rating"), ("t.sort2", "Year"), ("t.sort3", "Title"), ("media.row.next", "Next cards"), ("media.hero.pause", "Pause"), ("media.hero.resume", "Resume"), ("common.back", "Back")));

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static MediaCard Full(MediaShape shape = MediaShape.Poster, bool dimmed = false) => new("Harbour <b>", "/m/1") { Image = "/p/1.jpg", Kind = "Series", Year = "2024", Overlay = "S1 E7", Progress = 40, Heart = new MediaHeart("/like", false, ("id", "1")), SelectName = "pick", Value = "1", Rank = 3, Shape = shape, Dimmed = dimmed,
        MenuItems = [MenuItem.Link(null, "/x", text: "Add")] };

    [Fact]
    public void A_notebook_shape_adds_exactly_one_class_to_the_picture_and_the_default_is_unchanged()
    {
        var poster = Render(Full());
        Assert.Equal(poster, Render(Full(MediaShape.Poster)));
        Assert.Contains("<div class=\"media-pic\">", poster);
        Assert.DoesNotContain("notebook", poster);
        var book = Render(Full(MediaShape.Notebook));
        Assert.Equal(poster.Replace("class=\"media-pic\"", "class=\"media-pic notebook\""), book);
    }

    [Fact]
    public void A_square_shape_adds_exactly_one_class_to_the_picture()
        => Assert.Equal(Render(Full()).Replace("class=\"media-pic\"", "class=\"media-pic square\""), Render(Full(MediaShape.Square)));

    [Fact]
    public void A_dimmed_card_adds_exactly_one_class_to_the_picture_and_without_it_nothing_changes()
    {
        var plain = Render(Full());
        Assert.Equal(plain, Render(Full(dimmed: false)));
        Assert.DoesNotContain("dim", plain);
        Assert.Equal(plain.Replace("class=\"media-pic\"", "class=\"media-pic dim\""), Render(Full(dimmed: true)));
    }

    [Fact]
    public void A_card_has_one_link_with_the_escaped_title_and_the_controls_are_separate()
    {
        var html = Render(Full());
        Assert.Equal(1, Count(html, "class=\"media-link\""));
        Assert.Contains("Harbour &lt;b&gt;", html);
        Assert.DoesNotContain("Harbour <b>", html);
        Assert.Contains("<button", html);
        Assert.Contains("aria-pressed=\"false\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"liked\" value=\"true\">", html);
        Assert.Contains("type=\"checkbox\"", html);
        Assert.Contains("aria-label=\"Choose Harbour &lt;b&gt;\"", html);
        Assert.Contains("media-card ranked", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void A_liked_card_asks_to_take_the_like_away_and_the_progress_is_a_meter_of_the_kit()
    {
        var html = Render(new MediaCard("T", "/m") { Heart = new MediaHeart("/like", true), Progress = 40, Overlay = "12 min" });
        Assert.Contains("aria-pressed=\"true\"", html);
        Assert.Contains("name=\"liked\" value=\"false\"", html);
        Assert.Contains("role=\"meter\"", html);
        Assert.Contains("meter-w-40", html);
        Assert.Contains("Unlike T", html);
    }

    [Fact]
    public void The_heart_draws_a_full_heart_when_on_and_an_outline_when_off()
    {
        var on = Render(new MediaCard("T", "/m") { Heart = new MediaHeart("/like", true) });
        var off = Render(new MediaCard("T", "/m") { Heart = new MediaHeart("/like", false) });
        // both drawings are written; aria-pressed shows one of them (MediaHeart.css), so a script changes that word only
        Assert.Matches("aria-pressed=\"true\".*?heart-off.*?#heart-line\".*?heart-on.*?#heart\"", on);
        Assert.Matches("aria-pressed=\"false\".*?heart-off.*?#heart-line\".*?heart-on.*?#heart\"", off);
        Assert.Contains(".media-heart [aria-pressed=\"false\"] > .heart-on, .media-heart [aria-pressed=\"true\"] > .heart-off { display: none; }", MediaCss());
    }

    [Fact]
    public void A_card_without_a_picture_shows_the_icon_tile_and_leaves_out_what_it_was_not_given()
    {
        var html = Render(new MediaCard("T", "/m") { KindIcon = Ic.Book });
        Assert.DoesNotContain("<img", html);
        Assert.Contains("#book", html);
        Assert.DoesNotContain("media-foot", html);
        Assert.DoesNotContain("media-meta", html);
        Assert.DoesNotContain("<button", html);
        Assert.DoesNotContain("checkbox", html);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(101, null)]
    [InlineData(null, 0)]
    [InlineData(null, 100)]
    public void A_progress_outside_zero_to_hundred_and_a_rank_outside_one_to_ninety_nine_are_refused(int? progress, int? rank) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Progress = progress, Rank = rank }));

    [Fact]
    public void A_row_has_the_title_the_link_and_a_list_of_cards_in_the_kits_swipe()
    {
        var html = Render(new MediaRow(new MediaCard("A", "/a"), new MediaCard("B", "/b")) { Title = "Continue", AllHref = "/all" });
        Assert.Contains("<h2 class=\"ct\">Continue</h2>", html);
        Assert.Contains("href=\"/all\"", html);
        Assert.Contains("See all", html);
        Assert.Equal(2, Count(html, "<li>"));
        Assert.Contains("swipe media-scroll", html);
        Assert.DoesNotContain("<h2", Render(new MediaRow(new MediaCard("A", "/a"))));
    }

    [Fact]
    public void The_rank_list_is_an_ordered_list_and_the_big_number_is_decoration()
    {
        var html = Render(new RankList(null, new RankItem("One", "/1"), new RankItem("Two", "/2", Kind: "Film", Year: "2020")) { Title = "Top" });
        Assert.Contains("<ol class=\"media-rank-list\">", html);
        Assert.Equal(2, Count(html, "<li "));
        Assert.Equal(2, Count(html, "class=\"media-rank\" aria-hidden=\"true\""));
        Assert.Equal(2, Count(html, "class=\"media-link\""));
        Assert.Contains("Film · 2020", html);
    }

    [Fact]
    public void The_hero_has_both_buttons_and_escapes_its_words()
    {
        var html = Render(new MediaHero("A & B", "x <i>") { Primary = new LinkButton("/p", "t.go", true), Secondary = new LinkButton("/s", "t.go", ButtonKind.Neutral) });
        Assert.Contains("A &amp; B", html);
        Assert.Contains("x &lt;i&gt;", html);
        Assert.Equal(2, Count(html, "class=\"btn"));
    }

    [Fact]
    public void The_kind_bar_is_the_kits_capsule_with_one_current_kind_and_five_icons()
    {
        var html = Render(new MediaKindBar(MediaKind.Read, ["/w", "/a", "/r", "/l", "/p"]));
        Assert.Contains("class=\"capsule swipe\"", html);
        Assert.Equal(5, Count(html, "capsule-item"));
        Assert.Equal(1, Count(html, "aria-current=\"page\""));
        Assert.Contains("href=\"/r\" aria-current=\"page\"", html);
        Assert.Equal(5, Count(html, "<svg"));
        Assert.Throws<ArgumentException>(() => Render(new MediaKindBar(MediaKind.Watch, ["/w"])));
    }

    [Fact]
    public void An_episode_is_one_link_row_of_the_kit_with_the_state_and_the_meter_and_escapes_its_words()
    {
        var html = Render(new EpisodeCard("S1 \u00b7 F7", "Ice <b>") { Image = "/s.jpg", Facts = "42 min & more", Progress = 40, ResumeAt = "12:30", PlayHref = "/play/7" });
        Assert.Contains("class=\"row wrap\"", html);
        Assert.Equal(1, Count(html, "<a "));
        Assert.Equal(1, Count(html, "href=\"/play/7\""));
        Assert.Contains("S1 \u00b7 F7 \u00b7 Ice &lt;b&gt;", html);
        Assert.Contains("42 min &amp; more", html);
        Assert.Contains("Resume 12:30", html);
        Assert.Contains("role=\"meter\"", html);
        Assert.Contains("meter-w-40", html);
        Assert.Contains("media-pic backdrop", html);
        Assert.Contains("Seen", Render(new EpisodeCard("a", "b") { State = EpisodeState.Seen }));
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void An_episode_name_has_the_dot_only_between_two_words_in_the_list_and_the_tile_form()
    {
        string Name(string label, string title) => Render(new EpisodeCard(label, title) { PlayHref = "/p" });
        Assert.Contains("S1 \u00b7 F7 \u00b7 Ice", Name("S1 \u00b7 F7", "Ice"));
        Assert.DoesNotContain("\u00b7", Name("Volume 1", ""));
        Assert.Contains("Volume 1", Name("Volume 1", ""));
        Assert.DoesNotContain("\u00b7", Name("", "Thaw"));
        Assert.Contains("Thaw", Name("", "Thaw"));
        var tiles = Render(new EpisodeGrid(new EpisodeCard("Volume 1", "") { PlayHref = "/p" }, new EpisodeCard("", "Thaw") { PlayHref = "/p" }, new EpisodeCard("S1", "Ice") { PlayHref = "/p" }));
        Assert.Contains("href=\"/p\">Volume 1</a>", tiles);
        Assert.Contains("href=\"/p\">Thaw</a>", tiles);
        Assert.Contains("href=\"/p\">S1 \u00b7 Ice</a>", tiles);
        Assert.DoesNotContain("1 \u00b7<", tiles);
        Assert.DoesNotContain("episode-tick", tiles);         // nothing stands on one that was not seen
    }

    [Fact]
    public void A_missing_episode_leads_nowhere_and_has_no_bar_unless_started()
    {
        var html = Render(new EpisodeCard("S1 \u00b7 F9", "Open") { State = EpisodeState.Missing });
        Assert.DoesNotContain("<a ", html);
        Assert.DoesNotContain("role=\"meter\"", html);
        Assert.DoesNotContain("Play", html);
        Assert.Contains("Missing", html);
        Assert.Contains("Play", Render(new EpisodeCard("a", "b") { PlayHref = "/p" }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new EpisodeCard("a", "b") { Progress = 101 }));
    }

    [Fact]
    public void Continue_reading_has_one_link_and_a_menu_that_is_a_separate_control()
    {
        var html = Render(new ContinueReading("Book <i>", "/read/1") { Image = "/p.jpg", Unit = "Volume 16", Progress = 38, MenuItems = [MenuItem.Link(null, "/x", text: "Mark as read")] });
        Assert.Equal(1, Count(html, "href=\"/read/1\""));
        Assert.Contains("Book &lt;i&gt;", html);
        Assert.Contains("Volume 16", html);
        Assert.Contains("Continue", html);
        Assert.Contains("meter-w-38", html);
        Assert.Contains("Mark as read", html);
        Assert.Contains("aria-hidden=\"true\"", html);
        Assert.DoesNotContain("style=", html);
        var bare = Render(new ContinueReading("T", "/r"));
        Assert.DoesNotContain("role=\"meter\"", bare);
        Assert.DoesNotContain("menu", bare);
    }

    [Fact]
    public void The_preview_escapes_its_words_opens_the_trailer_in_a_new_tab_and_refuses_a_plain_address()
    {
        var p = new MediaPreview("A & B", "x <i>") { Facts = ["Series", "2024"], TrailerHref = "https://example.com/t", Actions = [new LinkButton("/play", "t.go", true)] };
        var html = Render(p);
        Assert.Contains("A &amp; B", html);
        Assert.Contains("x &lt;i&gt;", html);
        Assert.Contains("Series \u00b7 2024", html);
        Assert.Contains("target=\"_blank\"", html);
        Assert.Contains("noopener", html);
        Assert.DoesNotContain("style=", html);
        Assert.Throws<ArgumentException>(() => Render(new MediaPreview("T") { TrailerHref = "http://example.com/t" }));
        Assert.DoesNotContain("<a ", Render(new MediaPreview("T")));
    }

    [Fact]
    public void The_preview_goes_into_the_kits_side_panel_and_bottom_sheet()
    {
        var p = new MediaPreview("T", "text");
        var panel = Render(p.Panel("/back"));
        Assert.Contains("side-panel", panel);
        Assert.Contains("href=\"/back\"", panel);
        Assert.Contains("media-preview", panel);
        var sheet = Render(p.Sheet("prev"));
        Assert.Contains("<b-sheet", sheet);
        Assert.Contains("id=\"prev\"", sheet);
        Assert.Contains("media-preview", sheet);
    }

    [Fact]
    public void The_carousel_reaches_every_slide_by_links_without_script_and_wraps_the_arrows()
    {
        var html = Render(new HeroCarousel("hc", new MediaHero("One", "a"), new MediaHero("Two", "b"), new MediaHero("Three", "c")));
        Assert.Equal(3, Count(html, "aria-roledescription=\"slide\""));
        Assert.Equal(3, Count(html, "class=\"hero-dot\""));
        foreach (var n in new[] { 1, 2, 3 }) { Assert.Contains("id=\"hc-" + n + "\"", html); Assert.Contains("class=\"hero-dot\" href=\"#hc-" + n + "\"", html); }
        Assert.Contains("href=\"#hc-3\"", html);      // the first slide's "previous"
        Assert.Contains("Slide 2 of 3", html);
        Assert.Contains("tabindex=\"0\"", html);
        Assert.Contains("<b-hero>", html);
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("hero-carousel thin", html);
        Assert.Contains("hero-carousel thin", Render(new HeroCarousel("t", new MediaHero("One", "a"), new MediaHero("Two", "b")) { Thin = true }));
        Assert.DoesNotContain("hero-controls", Render(new HeroCarousel("one", new MediaHero("Only", "x"))));
        Assert.Throws<ArgumentException>(() => Render(new HeroCarousel("Bad Id", new MediaHero("a", "b"))));
        Assert.Throws<ArgumentException>(() => Render(new HeroCarousel("hc")));
    }

    [Fact]
    public void The_controls_lie_inside_the_banner_the_arrows_at_the_sides_and_pause_with_the_dots_in_one_pill()
    {
        var html = Render(new HeroCarousel("a", new MediaHero("x", "y"), new MediaHero("z", "w")) { Seconds = 8 });
        var nav = html[html.IndexOf("hero-controls", StringComparison.Ordinal)..];
        var pill = nav.IndexOf("class=\"hero-pill\"", StringComparison.Ordinal);
        Assert.True(pill > nav.IndexOf("href=\"#a-2\"", StringComparison.Ordinal));     // the previous arrow first
        Assert.True(nav.IndexOf("hero-pause", StringComparison.Ordinal) > pill && nav.IndexOf("hero-pause", StringComparison.Ordinal) < nav.IndexOf("hero-dots", StringComparison.Ordinal));
        Assert.True(nav.IndexOf("hero-dots", StringComparison.Ordinal) < nav.LastIndexOf("href=\"#a-2\"", StringComparison.Ordinal));     // the next arrow after the pill; without script it leads to the second slide
        var css = MediaCss();
        Assert.Contains("@media (min-width: 900px) { .hero-controls > a.btn:not(.top-act) { display: grid;", css);      // arrows wide only
        Assert.Contains("hero-fill var(--hero-interval, 8s)", css);      // the current dot still fills
        Assert.Contains("hero-dot\" href=\"#a-2\"", html);      // the no-script links stay
    }

    [Fact]
    public void The_carousel_advances_by_nothing_unless_asked_and_never_when_less_motion_is_wanted_and_is_smooth_only_in_the_script()
    {
        var css = MediaCss();
        Assert.DoesNotContain("scroll-behavior: smooth", css);
        var js = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "HeroCarousel.js"));
        Assert.Contains("prefers-reduced-motion: reduce", js);
        Assert.Contains("calm.matches ? 'instant' : 'smooth'", js);
        Assert.Contains("if (!seconds || paused || calm.matches", js);
        var plain = Render(new HeroCarousel("a", new MediaHero("x", "y"), new MediaHero("z", "w")));
        Assert.DoesNotContain("data-seconds", plain);
        Assert.DoesNotContain("hero-pause", plain);
        var timed = Render(new HeroCarousel("a", new MediaHero("x", "y"), new MediaHero("z", "w")) { Seconds = 8 });
        Assert.Contains("<b-hero data-seconds=\"8\">", timed);
        Assert.Equal(1, Count(timed, "class=\"btn ghost icon-only hero-pause\""));
        Assert.Contains("aria-pressed=\"false\"", timed);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new HeroCarousel("a", new MediaHero("x", "y")) { Seconds = 2 }));
    }

    [Fact]
    public void A_card_shows_its_availability_and_the_two_part_form_has_a_cover_link_and_a_pill_with_the_details_link()
    {
        var html = Render(new MediaCard("Harbour <b>", "/details/1") { Kind = "Series", Year = "2024", Language = "DE", Availability = MediaAvailability.Downloading, CoverHref = "/play/1" });
        Assert.Contains("media-card media-split", html);
        Assert.Equal(1, Count(html, "class=\"media-link\""));
        Assert.Equal(1, Count(html, "class=\"media-cover\""));
        Assert.Contains("href=\"/play/1\" aria-label=\"Play Harbour &lt;b&gt;\"", html);
        Assert.Contains("href=\"/details/1\"", html);
        Assert.Contains("class=\"media-body media-plate card\"", html);
        Assert.Contains("class=\"media-pill\"", html);
        Assert.Contains("<span>Series</span><span class=\"media-yr\">\u00b7 2024</span><span class=\"media-lang\">\u00b7 <svg", html);
        Assert.Contains("media-mark busy", html);
        Assert.Contains("aria-label=\"Downloading\"", html);
        Assert.DoesNotContain("style=", html);
        var plain = Render(new MediaCard("T", "/m"));
        Assert.DoesNotContain("media-cover", plain);
        Assert.DoesNotContain("media-mark", plain);
        Assert.DoesNotContain("media-cover", plain);
        Assert.DoesNotContain("media-split", plain);
        var have = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have });
        Assert.Contains("media-mark have", have);
        Assert.Contains("aria-label=\"Available\"", have);
        Assert.Contains("#check", have[have.IndexOf("media-mark", StringComparison.Ordinal)..]);        // a disc with a tick: available
        Assert.Contains("#arrow-down", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Downloading }));
        Assert.Contains("#clock", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Requested }));
        var plus = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Requestable });
        Assert.Contains("class=\"media-plus\"", plus);
        Assert.Contains("aria-label=\"Request\"", plus);
        Assert.DoesNotContain("media-mark", plus);
        Assert.DoesNotContain("media-mark", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Missing }));       // nothing at the corner for a title that is not there
        Assert.DoesNotContain("media-lang", Render(new MediaCard("T", "/m") { Kind = "Film" }));
        Assert.Throws<InvalidOperationException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, SelectName = "p" }));
    }

    [Fact]
    public void The_availability_mark_stands_top_left_the_menu_top_right_and_the_heart_beside_the_picture()
    {
        var html = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Downloading, Heart = new MediaHeart("/like", false), MenuItems = [MenuItem.Link(null, "/x", text: "Add")] });
        Assert.Equal(1, Count(html, "class=\"media-corner\""));
        Assert.Equal(1, Count(html, "class=\"media-tools\""));
        var tools = html.IndexOf("class=\"media-tools\"", StringComparison.Ordinal);
        Assert.True(html.IndexOf("class=\"media-mark ", StringComparison.Ordinal) < tools);
        Assert.InRange(html.IndexOf("menu-wrap", StringComparison.Ordinal), tools + 1, html.IndexOf("media-heart", StringComparison.Ordinal));       // the menu is on the cover, the heart after it
        Assert.Equal(1, Count(html, "class=\"media-fav\""));
        Assert.Contains("#heart-line", html); Assert.Contains("#heart\"", html);                                                                        // both are there, aria-pressed shows one: a script changes that word only
        Assert.Contains(".media-heart [aria-pressed=\"false\"] > .heart-on, .media-heart [aria-pressed=\"true\"] > .heart-off { display: none; }", MediaCss());
        Assert.True(html.IndexOf("menu-wrap", StringComparison.Ordinal) < html.IndexOf("class=\"media-pill\"", StringComparison.Ordinal));     // both on the cover, none in the meta line
        Assert.DoesNotContain("media-corner", Render(new MediaCard("T", "/m") { Heart = new MediaHeart("/like", false) }));
        Assert.DoesNotContain("media-tools", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have }));
        // neither is placed by itself on the cover: only the corner and the column are
        var css = MediaCss();
        Assert.DoesNotMatch(@"\.media-pic > [^{]*\.media-(heart|mark)[^{]*\{[^}]*position: absolute", css);
        Assert.Matches(@"\.media-tools \{[^}]*grid-template-columns: var\(--tool\); justify-content: end;", css);
        // the show rule of the menu and the play key: hidden from 600 px wide (whatever the browser says about hover), shown on hover, focus and an open menu
        Assert.Contains("  .media-tools .menu-wrap, .media-pic > :is(.media-play, .media-plus) { opacity: 0; }", css);
        Assert.Contains(".media-tools .menu-wrap[open] { opacity: 1; }", css);
        // the heart: one look (the owner, 23 Dec), the raised key on the cover, as large as its siblings; empty it comes with the pointer, where nothing hovers it always shows; no spot and no blur behind it
        Assert.Matches(@"\n\.media-fav \{ grid-area: 1 / 1;", css);
        Assert.DoesNotContain("data-heart", css);
        Assert.Contains("@media (min-width: 600px) and (hover: hover) { .media-card:not(.corners, :hover, :focus-within) .media-fav > .media-heart:not(:has([aria-pressed=\"true\"])) { opacity: 0; } }", css);
        Assert.Matches(@"\.media-fav > \.media-heart > \.btn\.icon-only:not\(\.top-act\) \{ width: 100%; height: 100%;", css);
        foreach (var line in css.Split('\n').Where(l => l.Contains("media-heart"))) { Assert.DoesNotContain("blur", line); Assert.DoesNotContain("--scrim-cover", line); }
    }

    [Fact]
    public void A_title_that_is_there_has_a_play_key_on_its_cover_also_when_it_is_started_and_a_requestable_one_keeps_its_plus()
    {
        var play = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, CoverHref = "/p" });
        Assert.Contains("class=\"media-play\" aria-hidden=\"true\"", play);
        Assert.Contains("#play", play[play.IndexOf("media-play", StringComparison.Ordinal)..]);
        Assert.Contains("#book", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, CoverHref = "/p", OverlayIcon = "book" }));
        Assert.Contains("media-play", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, CoverHref = "/p", Overlay = "S3 \u00b7 F1", Progress = 40 }));        // a started title has it too (its foot line and bar stay)
        Assert.Contains("media-play", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, CoverHref = "/p" }));
        Assert.DoesNotContain("media-play", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Downloading, CoverHref = "/p" }));
        Assert.DoesNotContain("media-play", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have }));                                                        // no cover link: nothing to play
        var plus = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Requestable, CoverHref = "/p" });
        Assert.Contains("class=\"media-plus\"", plus);
        Assert.DoesNotContain("media-play", plus);
    }

    [Fact]
    public void The_cover_is_a_plate_with_four_round_corners_and_its_foot_is_a_text_line_over_a_thin_bar()
    {
        var css = MediaCss();
        Assert.Matches(@"\.media-plate > \.media-pic \{[^}]*border-radius: var\(--r-card\);", css);
        Assert.Matches(@"\.media-foot \{[^}]*background: linear-gradient\(to top, var\(--scrim-cover\), transparent\)", css);       // a shade, not a dark block
        Assert.Contains(".media-foot > .meter-row { position: absolute; inset-inline: var(--s2); bottom: var(--s2);", css);                // the bar floats inside the cover (its round corners cut a bar at the edge)
        Assert.Matches(@"\.media-foot \.meter \{[^}]*height: 4px;[^}]*border-radius: var\(--r-full\);", css);                    // 4 px, round, flat
        var html = Render(new MediaCard("T", "/m") { Overlay = "S3 \u00b7 F1 \u00b7 11 min", Progress = 40 });
        Assert.True(html.IndexOf("media-said", StringComparison.Ordinal) < html.IndexOf("meter-w-40", StringComparison.Ordinal));
        Assert.Equal(1, Count(html, "class=\"media-foot\""));
    }

    [Fact]
    public void A_row_in_grid_mode_wraps_with_the_same_cards_and_has_no_sideways_scroller()
    {
        var cards = new[] { new MediaCard("A", "/a"), new MediaCard("B", "/b") };
        var grid = Render(new MediaRow(cards) { Title = "All", Wrap = true });
        Assert.Contains("class=\"media-wrap\"", grid);
        Assert.DoesNotContain("swipe", grid);
        Assert.DoesNotContain("b-swipe", grid);
        Assert.Equal(2, Count(grid, "<li>"));
        Assert.Equal(2, Count(grid, "class=\"media-link\""));
        Assert.Contains("swipe media-scroll", Render(new MediaRow(cards)));
    }

    [Fact]
    public void The_kind_line_keeps_the_kind_and_drops_the_later_facts_whole_and_the_plus_is_the_accent()
    {
        var html = Render(new MediaCard("T", "/m") { Image = "/p.jpg", Kind = "Anime", Year = "2024", Language = "DE" });
        Assert.Contains("<span>Anime</span><span class=\"media-yr\">\u00b7 2024</span><span class=\"media-lang\">\u00b7 <svg", html);
        Assert.Contains("#globe", html);                                                  // the language is a globe and "DE"
        Assert.Contains("</svg>DE</span>", html);
        Assert.DoesNotContain("#video", html);                                            // no kind icon in the meta line
        Assert.Contains("<span>Anime</span>", Render(new MediaCard("T", "/m") { Kind = "Anime" }));
        Assert.Contains("<span class=\"media-yr\">2024</span><span class=\"media-lang\">\u00b7 <svg", Render(new MediaCard("T", "/m") { Year = "2024", Language = "DE" }));
        Assert.Contains("<span class=\"media-lang\"><svg", Render(new MediaCard("T", "/m") { Language = "DE" }));
        var css = MediaCss();
        Assert.Contains(".media-kind > :is(.media-yr, .media-genre, .media-langs, .media-lang) { flex: none;", css);
        Assert.Matches(@"\.media-kind \{[^}]*flex-wrap: wrap;[^}]*height: 1lh; overflow: hidden;", css);     // a later fact that does not fit wraps out of sight, whole
        Assert.Matches(@"\.media-pill > \.media-title \{[^}]*white-space: nowrap; text-overflow: ellipsis;", css);     // the two-part card's title is one line
        Assert.Matches(@"\.media-key\) > span \{[^}]*background: var\(--own\); color: var\(--accent-ink\)", css);
    }

    [Fact]
    public void A_start_page_hero_has_a_poster_a_facts_line_with_the_star_first_and_no_paragraph_without_text()
    {
        var html = Render(new MediaHero("A <b>", "") { Image = "/b.jpg", Compact = true, Poster = "/p.jpg", Rating = "7.9", Facts = ["Anime", "2026", "Action"] });
        Assert.Contains("media-hero has-image compact", html);
        Assert.Contains("class=\"media-hero-poster\" aria-hidden=\"true\"", html);
        Assert.Contains("src=\"/p.jpg\"", html);
        Assert.Contains("class=\"media-rating\"", html);
        Assert.Contains("<span>\u00b7 Anime</span><span>\u00b7 2026</span><span>\u00b7 Action</span>", html);      // each fact by itself: one without room drops out whole
        Assert.True(html.IndexOf("media-rating", StringComparison.Ordinal) < html.IndexOf("Anime", StringComparison.Ordinal));
        Assert.DoesNotContain("<p>", html);
        Assert.Contains("A &lt;b&gt;", html);
        var plain = Render(new MediaHero("T", "x"));
        Assert.DoesNotContain("media-hero-poster", plain);
        Assert.DoesNotContain("media-facts", plain);
        Assert.DoesNotContain("compact", plain);
    }

    [Fact]
    public void A_details_hero_has_the_back_key_inside_the_banner_a_strong_scrim_and_no_poster_on_a_phone()
    {
        var html = Render(new MediaHero("T", "x") { Image = "/b.jpg", Poster = "/p.jpg", Back = "/list" });
        Assert.Contains("media-hero has-image has-back", html);
        Assert.Contains("class=\"media-hero-back\"", html);
        Assert.Contains("href=\"/list\"", html);
        Assert.True(html.IndexOf("media-hero-back", StringComparison.Ordinal) < html.IndexOf("<h2", StringComparison.Ordinal));
        Assert.DoesNotContain("media-hero-back", Render(new MediaHero("T", "x")));
        Assert.DoesNotContain("icon-only", html);                                   // a glass pill with the arrow AND the word, no round key
        var back = html[html.IndexOf("media-hero-back", StringComparison.Ordinal)..html.IndexOf("<h2", StringComparison.Ordinal)];
        Assert.Contains("#left", back);
        Assert.Contains("Back", back);                                              // the word is in the pill
        var css = MediaCss();
        Assert.Contains(".media-hero.has-image:not(.compact)::before { background: linear-gradient(to right, var(--scrim-cover), var(--scrim-cover) 70%, transparent)", css);
        Assert.Contains(".media-hero:not(.compact) > .media-hero-poster { display: none; }", css);
        Assert.Matches(@"\.media-hero > \.media-hero-back a\.btn\.ghost \{ --own: var\(--surface\); --btn-ink: var\(--text\); --btn-edge: var\(--raised\);", css);     // stronger than the ghost button's own look: a white 3D pill
        Assert.Contains(".card.media-hero.has-back { padding-block-start:", css);
    }

    [Fact]
    public void A_hero_with_a_picture_has_it_behind_the_words_and_one_without_is_the_plain_card()
    {
        var with = Render(new MediaHero("T", "x") { Image = "/b.jpg" });
        Assert.Contains("media-hero has-image", with);
        Assert.Contains("class=\"media-bg\" aria-hidden=\"true\"", with);
        Assert.True(with.IndexOf("media-bg", StringComparison.Ordinal) < with.IndexOf("<h2", StringComparison.Ordinal));
        var without = Render(new MediaHero("T", "x"));
        Assert.DoesNotContain("has-image", without);
        Assert.DoesNotContain("media-bg", without);
        var css = MediaCss();
        Assert.Contains("background: var(--scrim-cover)", css);
        Assert.Contains("min-height: calc(var(--media-w) * 2)", css);        // a height of its own, from the poster-width token (no new token)
        Assert.Contains("min-height: calc(var(--media-w) * 3)", css);
        Assert.Contains("linear-gradient(to right, var(--scrim-cover), transparent 70%)", css);      // wide: two layers darken the text side only
        Assert.Contains(":dir(rtl)::before { background: linear-gradient(to left, var(--scrim-cover), var(--scrim-cover) 40%, transparent 85%)", css);
    }

    [Fact]
    public void A_card_is_one_plate_with_the_cover_on_top_and_the_menu_on_the_cover_and_the_width_is_by_columns()
    {
        var html = Render(new MediaCard("T", "/m") { Kind = "Anime", Year = "2023", MenuItems = [MenuItem.Link(null, "/x", text: "Add")], Heart = new MediaHeart("/like", true) });
        Assert.Equal(1, Count(html, "class=\"media-body media-plate card\""));
        Assert.True(html.IndexOf("class=\"media-pic\"", StringComparison.Ordinal) < html.IndexOf("class=\"media-pill\"", StringComparison.Ordinal));
        Assert.DoesNotContain("menu-wrap", html[html.IndexOf("class=\"media-meta\"", StringComparison.Ordinal)..]);     // the menu is on the cover, not in the meta line
        Assert.True(html.IndexOf("media-heart", StringComparison.Ordinal) < html.IndexOf("class=\"media-pill\"", StringComparison.Ordinal));     // the heart is written before the words, outside the picture
        var css = MediaCss();
        foreach (var n in new[] { "2.65", "3.15", "4.15", "5.15", "6.15", "7.15", "8.15" }) Assert.Contains(".media-scroll > .media-list { --cols: " + n + "; }", css);      // a peek of the next card
        foreach (var n in new[] { 2, 3, 4, 5, 6, 7, 8 }) Assert.Contains(".media-wrap > .media-list { --cols: " + n + "; }", css);        // a grid: whole cards
        Assert.Contains("gap: var(--s3); --cols: 2.17; }", css);                      // a phone: the next card peeks in
        Assert.Contains("flex-wrap: wrap; gap: var(--s3); --cols: 2; }", css);           // a grid never shows half a card
        Assert.Contains(".media-list > li { flex: 0 0 calc((100cqw", css);
        Assert.Contains(".media-kind > span:first-of-type { flex: 0 1 auto; min-width: 0; }", css);      // the kind word gives way first; year and language never clip
        Assert.Contains("@media (max-width: 779px) { .media-row-tools > .btn.media-arrow { display: none; } }", css);             // the menu never squeezes the words
    }

    [Fact]
    public void A_row_head_has_the_link_and_two_arrows_for_script_and_a_grid_has_none()
    {
        var html = Render(new MediaRow(new MediaCard("A", "/a")) { Title = "Continue", AllHref = "/all" });
        Assert.Equal(2, Count(html, "media-arrow"));
        Assert.DoesNotContain(" hidden", html);                                      // drawn from the first paint; without script the stylesheet leaves them out
        Assert.Equal(1, Count(html, " disabled"));                                   // the row starts at its beginning
        Assert.Contains("@media (scripting: none) { .media-arrow { display: none; } }", MediaCss());
        Assert.Contains("aria-label=\"Previous cards\"", html);
        Assert.Contains("data-step=\"-1\"", html);
        Assert.Contains("data-step=\"1\"", html);
        Assert.Contains("<b-rowscroll>", html);
        Assert.True(html.IndexOf("href=\"/all\"", StringComparison.Ordinal) < html.IndexOf("media-arrow", StringComparison.Ordinal));
        var grid = Render(new MediaRow(new MediaCard("A", "/a")) { Title = "All", Wrap = true });
        Assert.DoesNotContain("media-arrow", grid);
        Assert.DoesNotContain("b-rowscroll", grid);
        var js = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "MediaRow.js"));
        Assert.Contains("calm.matches ? 'auto' : 'smooth'", js);
    }

    [Fact]
    public void A_ranked_card_in_a_row_is_a_full_card_with_the_digit_before_it_and_a_ten_has_the_smaller_digit()
    {
        var html = Render(new MediaRow(new MediaCard("A", "/a") { Rank = 3, Kind = "Anime", Year = "2023" }, new MediaCard("B", "/b") { Rank = 10 }) { Title = "Top 10" });
        Assert.Equal(2, Count(html, "media-card ranked"));
        Assert.Equal(2, Count(html, "class=\"media-body media-plate card\""));    // a full card each, not the small poster line
        Assert.True(html.IndexOf("class=\"media-rank\"", StringComparison.Ordinal) < html.IndexOf("class=\"media-body", StringComparison.Ordinal));
        Assert.Contains("class=\"media-rank two\"", html);
        Assert.Equal(1, Count(html, "class=\"media-rank\""));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "class=\"media-rank( two)?\" aria-hidden=\"true\"").Count);     // the digits are decoration
        var css = MediaCss();
        Assert.Contains(".media-list:has(.ranked) { --cols: 1.7;", css);        // a phone: 1.7 pairs
        Assert.Contains(".media-list .ranked > .media-body { position: relative; z-index: 1; margin-inline-start: 36%; }", css);
        Assert.Matches(@"is\(\.media-rank, \.media-item-rank\) \{[^}]*--own: var\(--accent-fill\);[^}]*var\(--m-top\)[^}]*var\(--m-bot\)[^}]*var\(--m-drop\)", css);       // raised as every part: the edges come from the pieces of the material
        Assert.DoesNotContain("text-shadow", css);
        Assert.Contains(".media-list .ranked > .media-rank.two {", css);
        Assert.Contains("class=\"media-rank-list\"", Render(new RankList(null, new RankItem("One", "/1"))));      // RankList stays as it was
    }

    [Fact]
    public void The_list_bar_is_a_get_form_with_search_tabs_filter_sort_direction_and_view_in_that_order()
    {
        var html = Render(new MediaListBar("/m", "t.tabs", new NavLink("/m?l=a", "t.a", true, Ic.Star), new NavLink("/m?l=b", "t.b"))
        {
            Query = "har\"bor", Keep = [("sort", "rating")], FilterHref = "#filter", FilterCount = 2,
            SortFields = [new MediaSortField("t.sort", "/m?s=rating", true), new MediaSortField("t.sort2", "/m?s=year")],
            DirectionHref = "/m?dir=asc", Descending = false, View = new MediaView(MediaViewMode.Tiles, 5, "/m?view=tiles", "/m?view=list"),
        });
        var css = MediaCss();
        Assert.Contains("method=\"get\"", html);
        Assert.Contains("id=\"media-bar-search\"", html);
        Assert.Contains("media-bar-filter\"", html);
        Assert.Contains(".media-bar-tools > b-menu { flex: 0 1 auto; min-width: 0; }", css);
        Assert.DoesNotContain("media-bar-find", html);                                // the field itself stands in the bar at every width
        Assert.Contains("value=\"har&quot;bor\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"sort\" value=\"rating\">", html);
        var order = new[] { "type=\"search\"", "class=\"capsule swipe\"", "href=\"#filter\"", "media-bar-sort", "media-bar-dir asc", "media-bar-view" }.Select(x => html.IndexOf(x, StringComparison.Ordinal)).ToArray();
        Assert.All(order, i => Assert.True(i >= 0));
        Assert.Equal(order.OrderBy(i => i), order);
        Assert.Contains("aria-current=\"page\"", html);
        Assert.Contains("list-bar-count", html);
        Assert.Contains("#filter", html);                                            // the filter key is a funnel
        Assert.DoesNotContain("#sliders", html);
        Assert.Contains("#star", html[html.IndexOf("class=\"capsule swipe\"", StringComparison.Ordinal)..html.IndexOf("href=\"#filter\"", StringComparison.Ordinal)]);      // a tab can carry an icon
        Assert.Contains("#arrow-up", html);                                          // ascending: an arrow up
        Assert.Contains("#arrow-down", Render(new MediaListBar("/m", "t.tabs") { DirectionHref = "/m" }));
        Assert.Contains("btn ghost icon-only", html[html.IndexOf("media-bar-dir", StringComparison.Ordinal)..]);        // a quiet key: no raised plate
        Assert.DoesNotContain("style=", html);
        var bare = Render(new MediaListBar("/m", "t.tabs"));
        Assert.DoesNotContain("capsule", bare);
        foreach (var gone in new[] { "btn-split", "media-bar-sort", "media-bar-view", "media-bar-dir", "media-view-panel" }) Assert.DoesNotContain(gone, bare);
        Assert.Contains("@container (min-width: 720px)", css);
        Assert.Contains(".media-bar-row { flex-flow: row nowrap; }", css);        // one row on a wide bar
        Assert.Contains("flex: 0 1 280px;", css);                                     // a wide pill
        Assert.Contains(".media-bar-search { display: flex; align-items: center;", css);       // a flex box, so the icon stands in the middle of its height
        Assert.Contains(".media-bar-search > .icon { top: 50%; translate: 0 -50%; }", css);
    }

    [Fact]
    public void On_a_phone_the_bar_is_one_line_with_the_search_and_two_icon_keys_and_the_sort_stands_in_the_view_panel()
    {
        var bar = Render(new MediaListBar("/m", "t.tabs") { TopBarSearch = true, FilterHref = "#f", FilterCount = 2, SortFields = [new MediaSortField("t.sort", "/m?s=a", true), new MediaSortField("t.sort2", "/m?s=b")], DirectionHref = "/m?dir=up", View = new MediaView(MediaViewMode.Tiles, null, "/a", "/b") });
        Assert.Contains("class=\"media-bar\"", bar);
        Assert.DoesNotContain("list-bar-search", bar);                                   // no page needs the shell's search icon for it
        var panel = bar[bar.IndexOf("media-view-sort", StringComparison.Ordinal)..];
        Assert.Contains("Sort by", panel);
        Assert.Contains("href=\"/m?s=a\" aria-current=\"true\"", panel);
        Assert.Contains("href=\"/m?dir=up\"", panel);
        Assert.DoesNotContain("media-view-sort", Render(new MediaListBar("/m", "t.tabs") { View = new MediaView(MediaViewMode.Tiles, null, "/a", "/b") }));
        var css = MediaCss();
        Assert.Contains(".media-bar-tools:has(.media-bar-view) > :is(b-menu:has(.media-bar-sort), .media-bar-dir) { display: none; }", css);
        Assert.Contains(".media-view-sort { display: none; }", css);                      // a wide bar has the sort key itself
        // the search field is as high and as round as the keys beside it (the owner, 23 Dec)
        Assert.Contains("height: var(--bar-key); min-height: 0; padding-block: 0; border-radius: var(--r-btn);", css);
        Assert.Contains(".media-bar .media-bar-tools .btn:not(.top-act) { height: var(--bar-key);", css);
        var sw = Render(new MediaSwitch("All", MenuItem.Link(null, "/a", current: true, text: "All"), MenuItem.Link(null, "/f", text: "Films")));
        Assert.Contains("class=\"slot-phone media-switch\"", sw);
        Assert.Contains("aria-current=\"true\"", sw);
    }

    [Fact]
    public void The_medium_on_a_phone_is_the_pages_name_with_the_medium_and_one_sheet_with_all_of_them()
    {
        MediaChoice[] kinds = [new("t.a", "/m", Ic.Grid), new("t.b", "/m/films", Ic.Film, true)];
        var page = new PageBody(); new MediaPlace("t.tabs", kinds).Put(page);
        var key = Render(page.TopSlot!);
        Assert.Contains("class=\"slot-phone media-place\" href=\"#media-kinds\"", key);
        Assert.Contains("#film", key);                                                    // the medium of now, with its icon
        Assert.DoesNotContain("#grid", key);
        var sheet = Render(page.Children.Single());
        Assert.Contains("id=\"media-kinds\"", sheet);
        Assert.Equal(1, Count(sheet, "aria-current=\"page\""));
        Assert.Contains("href=\"/m\"", sheet);
    }

    [Fact]
    public void A_long_list_says_its_page_and_leads_to_another_one_without_script()
    {
        var pages = new ListPages(2, 50, 183, (page, size) => "/m?p=" + page + "&per=" + size) { Path = "/m", PageField = "p", Keep = [("q", "a\"b")] };
        Assert.Equal(4, pages.Pages);
        var html = Render(pages);
        Assert.Contains("51", html); Assert.Contains("183", html);
        Assert.Contains("href=\"/m?p=1&amp;per=50\"", html); Assert.Contains("href=\"/m?p=3&amp;per=50\"", html); Assert.Contains("href=\"/m?p=1&amp;per=100\"", html);
        Assert.Contains("name=\"p\" min=\"1\" max=\"4\" value=\"2\"", html);
        Assert.Contains("name=\"q\" value=\"a&quot;b\"", html);
        Assert.Contains("method=\"get\"", html);
        Assert.Contains("aria-disabled=\"true\"", Render(new ListPages(4, 50, 183, (page, size) => "/m?p=" + page) { Path = "/m" }));      // the end: the arrow stays, without an address
        Assert.False(new ListPages(1, 50, 25, (_, _) => "/m") { Path = "/m" }.IsNeeded);
        Assert.Equal("", Render(new ListPages(1, 50, 25, (_, _) => "/m") { Path = "/m" }));
    }

    [Fact]
    public void The_sort_is_one_button_with_its_menu_below_listing_the_fields_with_a_tick_at_the_current_one()
    {
        var html = Render(new MediaListBar("/m", "t.tabs") { SortFields = [new MediaSortField("t.sort", "/m?s=rating"), new MediaSortField("t.sort2", "/m?s=year", true), new MediaSortField("t.sort3", "/m?s=title")] });
        var sort = html[html.IndexOf("class=\"menu-wrap media-bar-sort\"", StringComparison.Ordinal)..];
        Assert.DoesNotContain("btn-split", html);
        Assert.Equal(1, Count(html, "<summary"));                                    // ONE button
        Assert.Matches(@"<summary class=""btn[^>]*><svg[^>]*><use href=""[^""]*#sort""></use></svg><span>Year</span><svg[^>]*><use href=""[^""]*#down""></use></svg></summary>", sort);       // icon, the current field, chevron
        Assert.Contains("class=\"menu-label\">Sort by<", sort);                       // the heading
        Assert.Equal(3, Count(sort, "class=\"menu-item"));
        Assert.Equal(1, Count(sort, "aria-current=\"true\""));
        Assert.Contains("href=\"/m?s=year\" aria-current=\"true\"", sort);
        Assert.Contains("#check", sort);
        // the menu hangs under the button (never upwards), the chevron turns while it is open
        var menuCss = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Styles", "legacy-late.css"));       // the menu's place stands there, behind the rules it beats (decision 1083)
        Assert.Contains(".menu-wrap > .menu { position: absolute; top: calc(100% + var(--s2));", menuCss);
        Assert.Contains(".media-bar-sort[open] > summary > .icon:last-child { transform: rotate(180deg); }", MediaCss());
        Assert.Contains("<span>Sort</span>", Render(new MediaListBar("/m", "t.tabs") { SortFields = [new MediaSortField("t.sort", "/m?s=rating")] }));       // none current: the button says "Sort"
    }

    [Fact]
    public void The_view_panel_has_two_keys_that_are_links_and_one_slider_from_0_to_100_in_the_bars_form_that_works_without_script()
    {
        var html = Render(new MediaListBar("/m", "t.tabs") { View = new MediaView(MediaViewMode.List, 57, "/m?view=tiles", "/m?view=list") });
        var panel = html[html.IndexOf("class=\"menu media-view-panel\"", StringComparison.Ordinal)..];
        Assert.Contains("class=\"menu-wrap media-bar-view\"", html);                    // a small panel under the button, not a dialog
        Assert.DoesNotContain("<dialog", html);
        Assert.Contains("href=\"/m?view=tiles\"", panel);
        Assert.Contains("href=\"/m?view=list\" aria-current=\"true\"", panel);
        Assert.Contains("#grid", panel[..panel.IndexOf("media-view-head", StringComparison.Ordinal)]);
        Assert.Contains("#list", panel[..panel.IndexOf("media-view-head", StringComparison.Ordinal)]);
        Assert.Contains("<input class=\"rng pt-5 po-7\" id=\"media-view-size\" type=\"range\" name=\"zoom\" min=\"0\" max=\"100\" step=\"1\" value=\"57\" autocomplete=\"off\">", panel);       // the knob and its bar stand at the size that is used
        Assert.Contains("for=\"media-view-size\"", panel);
        Assert.True(panel.IndexOf("media-view-small", StringComparison.Ordinal) < panel.IndexOf("type=\"range\"", StringComparison.Ordinal));        // the small icon left, the large one right
        Assert.True(panel.IndexOf("type=\"range\"", StringComparison.Ordinal) < panel.IndexOf("media-view-large", StringComparison.Ordinal));
        Assert.Contains("type=\"submit\"", panel);
        Assert.Contains("#list", html[..html.IndexOf("class=\"menu media-view-panel\"", StringComparison.Ordinal)]);       // the button shows the current view's icon
        Assert.Contains("value=\"40\"", Render(new MediaListBar("/m", "t.tabs") { View = new MediaView(MediaViewMode.Tiles, null, "/a", "/b") }));          // no size yet: the default
        Assert.DoesNotContain("data-action", html);                                       // the size stays on this device unless the app names an address
        Assert.Throws<ArgumentException>(() => Render(new MediaListBar("/m", "t.tabs") { View = new MediaView(MediaViewMode.Tiles, 40, "/a", "/b") { SaveTo = "https://example.com/x" } }));
    }

    [Fact]
    public void The_steps_of_an_old_address_are_the_sizes_with_the_same_card_width()
    {
        Assert.Equal([0, 13, 26, 40, 53, 73, 100], new[] { "1", "2", "3", "4", "5", "6", "7" }.Select(MediaView.ReadSize).Select(n => n!.Value).ToArray());
        Assert.Equal([null, 0, 8, 100, null, null, null], new[] { null, "0", "8", "100", "101", "-1", "x" }.Select(MediaView.ReadSize).ToArray());
    }

    [Fact]
    public void Every_size_from_0_to_100_is_written_as_two_classes_the_stylesheet_knows_and_no_style_attribute()
    {
        var kit = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Styles", "legacy-late-2.css"));
        for (var n = 0; n <= 100; n++)
        {
            var html = Render(new MediaRow(new MediaCard("A", "/a")) { Size = n });
            Assert.Contains($"class=\"media-row stack s sized pt-{n / 10} po-{n % 10}\"", html);
            Assert.DoesNotContain("style=", html);
        }
        for (var n = 0; n <= 10; n++) Assert.Contains($".pt-{n} {{ --pt: {n}; }}", kit);
        for (var n = 0; n <= 9; n++) Assert.Contains($".po-{n} {{ --po: {n}; }}", kit);
        var css = MediaCss();
        Assert.Contains(".sized { --size: var(--media-size, calc(var(--pt, 4) * 10 + var(--po, 0))); }", css);      // the slider's one property wins over what the server wrote
        Assert.Contains(".media-row.sized .media-list > li { flex: 0 0 var(--card-w); }", css);
        Assert.DoesNotContain("sized", Render(new MediaRow(new MediaCard("A", "/a"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaRow(new MediaCard("A", "/a")) { Size = 101 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaRow(new MediaCard("A", "/a")) { Size = -1 }));
    }

    [Fact]
    public void A_picture_stands_on_a_calm_ground_in_a_box_whose_size_is_known_and_fades_in_only_when_it_comes_late()
    {
        var html = Render(new MediaCard("T", "/m") { Image = "/p.jpg" });
        Assert.Contains("<div class=\"media-pic\"><img src=\"/p.jpg\" alt=\"\" loading=\"lazy\" decoding=\"async\"><b-picture data-sign=\"/a/", html);
        Assert.Contains("#film\"></b-picture>", html);                                             // the sign of the kind, for a picture that cannot be loaded
        Assert.Contains("class=\"icon pic-sign\"", Render(new MediaCard("T", "/m")));             // and the same sign where there is none
        var css = MediaCss();
        Assert.Matches(@"\.media-pic \{[^}]*aspect-ratio: 2 / 3;[^}]*background: var\(--picture-wait\);", css);
        Assert.Matches(@"\.media-hero-poster \{[^}]*aspect-ratio: 162 / 228;[^}]*background: var\(--picture-wait-dark\);", css);
        Assert.Contains("@media (prefers-reduced-motion: reduce) { img.fading:has(+ b-picture) { animation: none; } }", css);
    }

    [Fact]
    public void The_app_chooses_when_a_picture_is_loaded_and_offers_smaller_files()
    {
        MediaCard Card(MediaLoad? load = null) => new("T", "/m") { Image = "/p.jpg", Load = load };
        var row = Render(new MediaRow(Card(), Card(), Card(MediaLoad.High), Card()) { EagerFirst = 2 });
        Assert.Equal(1, Count(row, "loading=\"lazy\""));                          // the first two at once, the third says it itself, the fourth lazy
        Assert.Equal(1, Count(row, "fetchpriority=\"high\""));
        Assert.Equal(4, Count(Render(new MediaRow(Card(), Card(), Card(), Card())), "loading=\"lazy\""));
        Assert.Equal(1, Count(Render(new MediaItemList(new MediaItem("A", "/a") { Image = "/p.jpg" }, new MediaItem("B", "/b") { Image = "/p.jpg" }) { EagerFirst = 1 }), "loading=\"lazy\""));

        // the first slide of a hero before everything else, the next ones after what is seen; none of them lazy, or the next slide would come empty
        MediaHero Slide() => new("T", "x") { Image = "/w.jpg", Poster = "/p.jpg", Compact = true };
        var hero = Render(new HeroCarousel("h", Slide(), Slide(), Slide()));
        Assert.Equal(1, Count(hero, "fetchpriority=\"high\""));
        Assert.Equal(4, Count(hero, "fetchpriority=\"low\""));
        Assert.DoesNotContain("loading=\"lazy\"", hero);
        Assert.DoesNotContain("fetchpriority", Render(Slide()));

        MediaSource[] small = [new(250, "/p?w=250"), new(500, "/p?w=500")];
        var card = Render(new MediaRow(new MediaCard("T", "/m") { Image = "/p.jpg", Sources = small }) { Size = 40 });
        Assert.Contains("<img srcset=\"/p?w=250 250w, /p?w=500 500w\" sizes=\"auto, (max-width: 640px) 41vw, 164px\" src=\"/p.jpg\"", card);       // the width the size gives the card (the stylesheet has the same formula)
        Assert.Contains("sizes=\"(max-width: 640px) 41vw, 164px\"", Render(new MediaRow(new MediaCard("T", "/m") { Image = "/p.jpg", Sources = small }) { Size = 40, EagerFirst = 1 }));        // auto is for lazy pictures only
        Assert.Contains("sizes=\"auto, (max-width: 640px) 56px, 72px\"", Render(new MediaItemList(new MediaItem("T", "/m") { Image = "/p.jpg", Sources = small })));
        Assert.DoesNotContain("srcset", row);
        foreach (var bad in new[] { "javascript:x", "/a b", "/a,b", "" }) Assert.Throws<ArgumentException>(() => Render(new MediaCard("T", "/m") { Image = "/p.jpg", Sources = [new(250, bad)] }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Image = "/p.jpg", Sources = [new(0, "/p")] }));
    }

    [Fact]
    public void The_row_is_one_row_at_every_width_and_every_meter_width_the_parts_write_has_its_rule_in_the_kit()
    {
        var css = MediaCss();
        // only the grid mode (Wrap) wraps among the rows; the kind line (a fact that does not fit leaves it whole), the facts of a banner (the same), a phone's details facts and the head over the episodes wrap too, nothing else
        var plain = System.Text.RegularExpressions.Regex.Replace(css, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        var wrapping = System.Text.RegularExpressions.Regex.Matches(plain, @"([^{}]+)\{[^}]*flex-wrap: wrap").Select(m => m.Groups[1].Value.Trim()).ToArray();
        Assert.Equal([".media-kind", ".media-wrap > .media-list", ".media-hero.compact .media-facts", ".media-tags", ".media-hero:not(.compact) .media-facts", ".episode-keys", ".episode-grid.pic-side .episode-acts", ".sized > .episode-grid.pic-side .episode-acts", ".episode-head:has(> .media-sizer):has(.season-tabs.many)", ".title-head-facts", ".title-head-second", ".title-head-keys, .title-head-second", ".unfold > b-menu > .menu-wrap::details-content", ".media-item-facts", ".media-item-acts"], wrapping);      // the seasons and the view are one row at every width (owner, 23 Dec)
        Assert.Contains(".media-wrap > .media-list { display: flex; flex-wrap: wrap;", css);
        Assert.DoesNotMatch(@"\.media-scroll[^{]*\{[^}]*overflow: visible", css);
        var kit = Repo.AllCss();
        for (var n = 0; n <= 100; n++) Assert.Contains(".meter-w-" + n + " { width: " + n + "%; }", kit);
        Assert.Contains(".mfill { display: block; width: 0; height: 100%;", kit);
        // the fill is never empty at the start: no animation of the width, no backwards fill; a stub that scales up, and none under reduced motion
        Assert.DoesNotContain("animation: grow", kit);
        Assert.DoesNotContain("backwards", kit[kit.IndexOf(".mfill { display: block;", StringComparison.Ordinal)..][..300]);
        // the label wins over the value: the head wraps (the value goes under it), the label is never cut with an ellipsis
        var head = kit[kit.IndexOf(".meter-head {", StringComparison.Ordinal)..][..400];
        Assert.Contains("flex-wrap: wrap", head);
        var label = kit[kit.IndexOf(".meter-label {", StringComparison.Ordinal)..][..200];
        Assert.DoesNotContain("text-overflow: ellipsis", label[..label.IndexOf('}')]);
        Assert.DoesNotContain("meter-fill", kit);       // no animation when a page loads (owner): the bar stands full at once
        foreach (var v in new[] { 24, 50, 100 }) Assert.Contains("mfill meter-w-" + v + "\"", Render(new Meter(v, 100) { Bare = true, LabelKey = "media.progress" }));
    }

    [Fact]
    public void A_hero_writes_more_buttons_after_the_second()
    {
        var html = Render(new MediaHero("T", "x") { Primary = new LinkButton("/a", "t.go", true), Secondary = new LinkButton("/b", "t.go", ButtonKind.Neutral), More = [new LinkButton("/c", "t.go", ButtonKind.Quiet), new LinkButton("/d", "t.go", ButtonKind.Quiet)] });
        Assert.Equal(4, Count(html, "class=\"btn"));
        Assert.True(html.IndexOf("href=\"/d\"", StringComparison.Ordinal) > html.IndexOf("href=\"/b\"", StringComparison.Ordinal));
    }

    [Fact]
    public void A_details_hero_has_white_tags_a_progress_block_inside_and_the_kits_own_buttons_with_the_poster_at_the_left()
    {
        var html = Render(new MediaHero("T", "x")
        {
            Image = "/b.jpg", Poster = "/p.jpg", Back = "/list",
            Tags = [new MediaTag("Anime"), new MediaTag("7.9", Lead: "AniList", IconName: Ic.Star, Href: "/al"), new MediaTag("Here 16 of 24", Dot: MediaDot.Ok)],
            Progress = new MediaHeroProgress("4 of 24 seen <b>", "Next: S1 E5", 17),
            Primary = new LinkButton("/p", "t.go", true), Secondary = new LinkButton("/s", "t.go", ButtonKind.Neutral),
        });
        var css = MediaCss();
        Assert.Equal(3, Count(html, "class=\"media-tag\""));
        Assert.Contains("<a class=\"media-tag\" href=\"/al\">AniList<svg", html);
        Assert.Contains("</svg>7.9</a>", html);
        Assert.Contains("<span class=\"media-sign ok\" aria-hidden=\"true\"><svg", html);                          // a sign with an icon, no bare dot
        Assert.Contains("#check", html[html.IndexOf("media-sign ok", StringComparison.Ordinal)..]);
        Assert.Contains("</span>Here 16 of 24", html);
        Assert.DoesNotContain("media-dot", html);
        Assert.DoesNotContain("media-facts", html);                                   // the pills replace the facts line
        Assert.True(html.IndexOf("media-tags", StringComparison.Ordinal) < html.IndexOf("media-hero-progress", StringComparison.Ordinal));
        Assert.True(html.IndexOf("media-hero-progress", StringComparison.Ordinal) < html.IndexOf("media-actions", StringComparison.Ordinal));     // the block stands above the buttons, inside the banner
        Assert.Contains("<b>4 of 24 seen &lt;b&gt;</b><span>Next: S1 E5</span>", html);
        Assert.Contains("meter-w-17", html);
        Assert.Contains("class=\"cluster media-actions\"", html);
        Assert.True(html.IndexOf("media-hero-poster", StringComparison.Ordinal) < html.IndexOf("class=\"stack\"", StringComparison.Ordinal));      // the poster before the text column: at the left
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("media-tags", Render(new MediaHero("T", "x") { Facts = ["Anime"] }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaHero("T", "x") { Progress = new MediaHeroProgress("a", null, 101) }));
        Assert.Contains(".media-hero:not(.compact):has(> .media-hero-poster) { display: grid; grid-template-columns:", css);       // wide: poster column, text column
        Assert.Contains(".media-hero:not(.compact) > .media-hero-poster { position: relative; inset: auto;", css);                                  // upright, not turned
        Assert.DoesNotContain(".media-hero:not(.compact) .media-actions > .btn:not(.go) { background: var(--glass-fill);", css);                                 // no glass: the Look's own 3D keys (owner, 22 Dec)
        Assert.Matches(@"\.media-tag \{[^}]*color: inherit; white-space: nowrap;", css);                                               // plain words, no pills (owner, 22 Dec)
        Assert.DoesNotMatch(@"\.media-tag \{[^}]*(background|box-shadow):", css);
        Assert.Contains(".media-hero:not(.compact) .media-actions { display: grid; grid-template-columns: 1fr 1fr; }", css);        // a phone: two to a row
        Assert.Contains(".media-actions > :is(:is(.btn.go, form:has(.btn.go)):first-child,", css);                                     // and the main one over the full width, a link or a post
    }

    [Fact]
    public void The_details_banner_has_what_is_there_in_its_facts_and_buttons_that_post()
    {
        var html = Render(new MediaHero("T", "x")
        {
            Tags = [new MediaTag("Anime"), new MediaTag("2026")], Availability = MediaAvailability.Partial, AvailabilityCount = (16, 25),
            PrimaryPost = new PostButton("/ask", "media.play") { Kind = ButtonKind.Primary, Mini = false },
            Actions = [new LinkButton("/trailer", "media.play", ButtonKind.Neutral), new PostButton("/list", "media.more") { Kind = ButtonKind.Neutral, Mini = false, Fields = [("liked", "true")] }],
        });
        Assert.Contains("<span class=\"media-tag\">2026</span><span class=\"media-state partial\" role=\"img\" aria-label=\"16 of 25 available\"", html);                       // the same form as in the list view
        Assert.Contains("<span>16 / 25</span>", html);
        Assert.Matches("action=\"/ask\".*href=\"/trailer\".*action=\"/list\"", html);                                          // the order given
        Assert.Contains("name=\"liked\" value=\"true\"", html);
        Assert.DoesNotContain("media-state", Render(new MediaHero("T", "x") { Tags = [new MediaTag("Anime")] }));
    }

    private static EpisodeCard Told(string label = "S1 \u00b7 F5") => new(label, "Thaw") { Facts = "24 min", Summary = "A <made-up> story", Aired = "12 Dec" };

    [Fact]
    public void An_episode_tile_has_its_words_under_the_picture_and_the_bar_between_them()
    {
        var html = Render(new EpisodeGrid(
            Told("S1 \u00b7 F4"),
            new EpisodeCard("S1 \u00b7 F5", "Ice <b>") { Image = "/s.jpg", Facts = "24 min", HereText = "15 min left", Aired = "19 Dec", Progress = 38, PlayHref = "/play/5", Id = "e5" },
            new EpisodeCard("S1 \u00b7 F6", "Gone") { State = EpisodeState.Missing }));
        Assert.Contains("<ul class=\"episode-grid pic-top\">", html);
        Assert.Equal(3, Count(html, "class=\"episode-tile"));
        Assert.Contains("<strong><a class=\"episode-link\" href=\"/play/5\">S1 \u00b7 F5 \u00b7 Ice &lt;b&gt;</a></strong>", html);
        Assert.Equal(1, Count(html, "class=\"episode-link\""));                                                   // only what can be played leads on
        Assert.Contains("<span class=\"episode-facts\"><span>24 min</span><span class=\"episode-date\">12 Dec</span></span>", html);
        Assert.Contains("<p class=\"episode-about\">A &lt;made-up&gt; story</p>", html);
        Assert.Contains("class=\"episode-tile current\" id=\"e5\"", html);
        Assert.Contains("<b class=\"episode-here\">15 min left</b><span class=\"episode-date\">19 Dec</span>", html);
        Assert.Equal(1, Count(html, "class=\"episode-bar\""));                                                    // only a started one, and never on the picture
        Assert.True(html.IndexOf("episode-bar", StringComparison.Ordinal) > html.IndexOf("/s.jpg", StringComparison.Ordinal) && html.IndexOf("episode-bar", StringComparison.Ordinal) < html.IndexOf("Ice &lt;b", StringComparison.Ordinal));
        Assert.Contains("meter-w-38", html);
        Assert.Contains("episode-tile missing", html);
        Assert.DoesNotContain("style=", html);

        // a row: the bar stands in the column of the words, before what the episode is about
        var row = Render(new EpisodeGrid(new EpisodeCard("5", "Ice") { Summary = "About", Progress = 38, HereText = "15 min left" }) { Layout = EpisodeLayout.List });
        Assert.Contains("<ul class=\"episode-grid pic-side\">", row);
        Assert.Contains("class=\"media-pic backdrop\"", row);
        Assert.Matches("<div class=\"episode-bar\">.*</div><p class=\"episode-about\">About</p></div></div></li>", row);
        // the list form is as it was
        var list = Render(new EpisodeCard("a", "b") { PlayHref = "/p" });
        Assert.Contains("class=\"row wrap\"", list);
        Assert.DoesNotContain("episode-tile", list);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new EpisodeGrid(new EpisodeCard("a", "b") { Progress = 101 })));
    }

    [Fact]
    public void A_seen_episode_is_quiet_and_its_keys_have_words()
    {
        var keys = new EpisodeSeen("/seen", ("id", "4")) { UpTo = true };
        var open = Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { SeenPost = keys }));
        Assert.DoesNotContain("episode-tick", open);                                                             // nothing empty for one not seen
        Assert.Contains("<div class=\"episode-keys\" role=\"group\" aria-label=\"4 \u00b7 Ice\"><form method=\"post\" action=\"/seen\">", open);
        Assert.Contains("name=\"id\" value=\"4\"", open);
        Assert.Matches("name=\"seen\" value=\"true\">.*<span>Seen</span>", open);
        Assert.Matches("name=\"seen\" value=\"upto\">.*<span>Up to here</span>", open);
        var seen = Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { SeenPost = keys, State = EpisodeState.Seen }));
        Assert.Contains("class=\"episode-tile seen\"", seen);
        Assert.Contains("<span class=\"seen-sign episode-tick\" role=\"img\" aria-label=\"Seen\">", seen);
        Assert.Contains("<span>Not seen</span>", seen);
        Assert.DoesNotContain("value=\"upto\"", seen);
        // a volume is read, a track heard; without "up to here" there is one key; the post may swap parts of the page
        var read = Render(new EpisodeGrid(new EpisodeCard("Band 1", "") { SeenPost = new EpisodeSeen("/seen") { Word = EpisodeWord.Read, SwapParts = ["episodes", "head"] } }) { Poster = true });
        Assert.Contains("<ul class=\"episode-grid posters\">", read);
        Assert.DoesNotContain("backdrop", read);
        Assert.Contains("<span>Read</span>", read);
        Assert.DoesNotContain("upto", read);
        Assert.Contains("<b-swap data-parts=\"episodes head\">", read);
        Assert.Equal("media.episode.unheard", EpisodeSeen.TextKey(EpisodeWord.Heard, undo: true));

        FormData Posted(string value) => new(new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["seen"] = value }));
        Assert.True(EpisodeSeen.Wanted(Posted("true")));
        Assert.False(EpisodeSeen.WantedUpTo(Posted("true")));
        Assert.True(EpisodeSeen.Wanted(Posted("upto")));
        Assert.True(EpisodeSeen.WantedUpTo(Posted("upto")));
        Assert.False(EpisodeSeen.Wanted(Posted("false")));

        // on a computer the keys come with the pointer and the keyboard focus; on a touch screen the words lead to the sheet
        var css = MediaCss();
        Assert.Contains(".episode-tile:is(:hover, :focus-within) :is(.episode-keys, button.seen-sign.open) { opacity: 1; }", css);
        Assert.Matches(@"\.episode-tick \{[^}]*bottom: var\(--s2\); inset-inline-end: var\(--s2\);", css);       // the sign stands as far from the lower edge as from the side
        Assert.Contains("@media (hover: none) and (pointer: coarse), (max-width: 599px)", css);
        var touch = Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { SheetHref = "/title/1/episode/4", SeenPost = keys }));
        Assert.Contains("<a class=\"episode-more\" href=\"/title/1/episode/4\" data-dialog aria-label=\"More about 4 \u00b7 Ice\">", touch);
        Assert.DoesNotContain("episode-more", open);
    }

    [Fact]
    public void The_head_over_the_episodes_holds_the_season_and_the_view_and_stays_in_view()
    {
        var seasons = new Chips("t.go", new Chip("/t?season=1", null, true, Text: "Season 1"), new Chip("/t?season=2", null, false, Text: "Season 2"));
        var html = Render(new EpisodeHead(seasons, new Capsule("t.go", new NavLink("/t", "media.play", true), new NavLink("/t?view=list", "media.more"))) { Blocks = new Chips("t.go", new Chip("/t?from=101", null, false, Text: "101 - 200")) });
        Assert.Matches("^<div class=\"episode-head\"><div class=\"episode-choice\">.*Season 2.*101 - 200.*</div><nav class=\"capsule swipe\"", html);
        Assert.Equal("", Render(new EpisodeHead(null, null)));
        Assert.Matches(@"\.episode-head \{ position: sticky;", MediaCss());
    }

    [Fact]
    public void The_details_banner_cuts_a_long_text_to_four_lines_on_a_phone_with_a_more_key_and_no_script()
    {
        var text = new string('a', MediaHero.ShortFrom);
        var html = Render(new MediaHero("T", text) { ShortOnPhone = true });
        Assert.Contains("<p class=\"media-text-cut\">", html);
        Assert.Contains("<details class=\"media-more\"><summary><span class=\"more\">", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("media-more", Render(new MediaHero("T", "short") { ShortOnPhone = true }));      // a short text stays whole
        Assert.DoesNotContain("media-more", Render(new MediaHero("T", text)));                                 // off by default
        var css = MediaCss();
        Assert.Contains(".media-hero .media-text-cut { display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 4;", css);
        Assert.Contains(".media-hero:has(.media-more[open]) .media-text-cut { display: block;", css);
        Assert.Contains(".media-more { display: none; }", css);                                                // wide: no key
    }

    [Fact]
    public void The_cover_lifts_and_the_picture_zooms_on_hover_only_with_a_mouse_on_a_wide_screen_and_not_under_reduced_motion()
    {
        var css = MediaCss();
        var at = css.IndexOf("@media (min-width: 900px) and (hover: hover) and (prefers-reduced-motion: no-preference) {", StringComparison.Ordinal);
        Assert.True(at >= 0);
        var block = css[at..css.IndexOf("\n}", at, StringComparison.Ordinal)];
        Assert.Contains(".media-card:hover:not(.media-split:has(.media-pill:hover)) .media-plate > .media-pic { translate: 0 -3px; }", block);       // not while the pointer is over the words, which have a goal of their own
        Assert.Contains("scale: 1.045;", block);
        Assert.Contains("clip-path:", block);                                         // the zoomed picture stays inside the plate
        Assert.DoesNotContain("transform:", block);
    }

    [Fact]
    public void The_size_slider_acts_through_one_property_with_script_and_the_apply_button_stays_without_it()
    {
        var html = Render(new MediaListBar("/m", "t.tabs") { View = new MediaView(MediaViewMode.Tiles, 30, "/a", "/b") });
        Assert.Contains("<b-viewsize data-cookie=\"media_zoom\" data-old=\"size\">", html);
        var at = html.IndexOf("<b-viewsize", StringComparison.Ordinal);
        Assert.True(at < html.IndexOf("type=\"range\"", StringComparison.Ordinal));
        Assert.True(html.IndexOf("type=\"submit\"", StringComparison.Ordinal) < html.IndexOf("</b-viewsize>", StringComparison.Ordinal));      // the button is inside, the script hides it
        Assert.DoesNotContain(" hidden", html[at..]);                                                 // and it is not hidden by the server
        var js = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "MediaView.js"));
        Assert.DoesNotContain("requestSubmit", js);                                                  // no reload
        Assert.DoesNotContain("location.assign", js);
        Assert.Contains("size: '--media-size'", js);
        Assert.Contains("this.#parent.style.setProperty(kind.size, input.value);", js);      // one property on the element that holds the rows ...
        Assert.Contains("if (!this.#frame) this.#frame = requestAnimationFrame(resize);", js);        // ... at most once per frame
        Assert.Contains("SameSite=Lax", js);
        Assert.Contains("url.pathname !== location.pathname", js);                                    // only the page's own links
        Assert.Contains("scroller(el).scrollBy({ top: moved, behavior: 'instant' });", js);           // the titles do not jump away
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void The_size_slider_stands_on_its_own_and_moves_the_episodes_with_a_size_of_their_own()
    {
        var own = Render(new MediaSizer(30));
        Assert.Contains("<b-viewsize class=\"media-sizer\" data-cookie=\"media_zoom\" data-old=\"size\">", own);
        Assert.DoesNotContain("id=\"media-view-size\"", own);                                         // it may stand beside a bar that has one
        var episodes = Render(MediaSizer.ForEpisodes(80));
        Assert.Contains("data-cookie=\"episode_zoom\" data-of=\"episodes\">", episodes);
        Assert.Contains("name=\"episodes\"", episodes);
        Assert.Contains("class=\"episode-wrap sized pt-8 po-0\"", Render(new EpisodeGrid() { Size = 80 }));
        Assert.DoesNotContain("sized", Render(new EpisodeGrid()));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new EpisodeGrid() { Size = 101 }));
        Assert.Throws<ArgumentException>(() => Render(new MediaSizer(30) { SaveTo = "https://example.com/size" }));
    }

    [Fact]
    public void The_discover_look_of_the_draft_cards_rows_and_hero_controls_in_the_rules()
    {
        var css = MediaCss();
        Assert.Contains(".media-said .icon { --icon-area: currentColor; }", css);                                      // the play triangle in the foot is filled
        Assert.Matches(@"\.media-foot \{[^}]*linear-gradient\(to top, var\(--scrim-cover\), transparent\), linear-gradient\(to top, var\(--scrim-cover\), transparent 60%\)", css);       // a gradient from the bottom
        Assert.Matches(@"\.media-corner \{ --mark: clamp\(18px, 15% \+ 5px, 44px\);[^}]*grid-template-columns: var\(--mark\) minmax\(0, auto\) minmax\(calc\(14% \+ 15px\), 1fr\);", css);       // the sign grows and shrinks with the cover
        Assert.Matches(@"\.media-pill > \.media-title \{[^}]*color: var\(--text\); font-size: 0\.875rem; font-weight: 600;", css);
        Assert.Matches(@"\.media-row > \.cluster > h2 \{[^}]*color: var\(--text\); font: 700 1\.375rem", css);        // 22 px, bold, the text colour
        Assert.Contains(".media-row-tools > a.media-all {", css);
        Assert.Matches(@"\.media-row-tools > \.btn\.media-arrow:not\(\.top-act\) \{ width: 32px; height: 32px;[^}]*box-shadow: none; border: 1px solid", css);   // quiet with a thin line
        Assert.Contains(".hero-carousel { --hero-bar: 40px; --hero-pause: 30px; --mark-w: 8px; --mark-h: 8px; --mark-gap: 10px;", css);           // hollows of 8 px
        Assert.Contains(".hero-carousel.thin { --hero-bar: 32px; --hero-pause: 28px; --mark-w: 16px; --mark-h: 4px;", css);                      // or thin lines (decision 1103)
        Assert.Contains(".hero-dot[aria-current=\"true\"]::before { width: 32px;", css);                                 // the current one a groove of 32 px
        Assert.Matches(@"\.hero-slides \{[^}]*padding: 0;", css);                                                      // no strip under the banner
        Assert.Matches(@"\.hero-carousel \{[^}]*display: grid; gap: 0;", css);
        Assert.Contains("  .media-bar-tools { flex: 0 0 auto; margin-inline-start: auto; }", css);                     // the tools at the right edge
        var html = Render(new MediaRow(new MediaCard("A", "/a")) { Title = "T", AllHref = "/all" });
        Assert.Contains("<a class=\"media-all\" href=\"/all\"><span>See all</span><svg", html);                          // the chevron after the words
    }

    [Fact]
    public void The_phone_bar_has_round_keys_as_high_as_its_search_close_rows_and_a_smaller_hero_pill()
    {
        var css = MediaCss();
        var at = css.IndexOf("@container (max-width: 599px) {\n  .media-bar-row { gap: 12px; }", StringComparison.Ordinal);
        Assert.True(at >= 0);
        var block = css[at..css.IndexOf("\n}", at, StringComparison.Ordinal)];
        Assert.DoesNotContain("capsule-item", block);                                                                  // the tabs are the kit's tray, as high as everywhere
        Assert.Contains("@media (max-width: 599px) { .media-bar { --bar-key: var(--input-h); } }", css);               // 44 px to hit: the search and the keys
        Assert.Contains("width: var(--bar-key); height: var(--bar-key); min-width: 0;", css);
        Assert.Contains("@media (max-width: 599px) {\n  .hero-carousel:not(.thin) { --hero-bar: 34px; --hero-pause: 26px; }", css);
        Assert.Matches(@"\.media-hero\.compact h2 \{ margin: 0; font-size: 1\.1875rem;[^}]*-webkit-line-clamp: 4;", css);   // 19 px, at most 4 lines
        // the switch is the left part of the phone's bar, in place of the page's name and without the app icon (TopBar.css, for every part in the slot)
        var bar = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
        Assert.Contains(".shell:not(.in-desk) .shell-head:has(> .top-slot > *) > :is(.head-brand, .shell-title, .grow) { display: none; }", bar);
        Assert.Contains(".shell:not(.in-desk) .shell-head > .top-slot:has(> *) { display: flex; flex: 1 1 0; justify-content: flex-start; min-width: 0; }", bar);
    }

    [Fact]
    public void Round_icon_keys_are_circles_and_a_card_keeps_one_size_and_has_no_empty_menu_and_an_optional_id()
    {
        var kit = Repo.AllCss();
        // one definition of the round key (Button.css and legacy-button.css): as wide as it is high, at every size and on a touch screen
        Assert.Contains(".btn.icon-only { height: 40px;", kit);
        Assert.Contains(".btn.icon-only{ width: 40px; min-width: 0;}", kit);
        Assert.Contains(".btn.icon-only, .btn.sm.icon-only { height: var(--touch);", kit);
        Assert.Contains(".btn.icon-only, .btn.sm.icon-only{ width: var(--touch);}", kit);
        var css = MediaCss();
        Assert.Contains(".media-pic > img { position: absolute; inset: 0; width: 100%; height: 100%;", css);       // the picture is no part of the cover's size: every card of a row has the same
        Assert.Contains(".media-tools .menu-wrap > summary:is(.btn, .icon-only):not(.top-act) { position: relative; width: 100%; height: auto; aspect-ratio: 1; min-width: 0; min-height: 0; padding: 0; border-radius: 50%; }", css);
        Assert.Contains(".media-pic > :is(.media-play, .media-plus) { opacity: 0; }", css);                       // the plus follows the show rule of the heart and the play key
        Assert.Contains("> :is(.media-play, .media-plus) { opacity: 1; }", css);
        Assert.Contains(".media-tools .menu-wrap > .menu { min-width: 0; width: max-content;", css);              // the menu is no wider than the card
        Assert.Contains("@keyframes hero-fill { from { clip-path: inset(0 100% 0 0 round 4px); } to { clip-path: inset(0 0 0 0 round 4px); } }", css);      // both ends round while it fills
        Assert.DoesNotContain("scaleX", css[css.IndexOf("@keyframes hero-fill", StringComparison.Ordinal)..][..300]);
        // no items: no menu; an id: on the plate
        Assert.DoesNotContain("menu-wrap", Render(new MediaCard("T", "/m") { MenuItems = [], Heart = new MediaHeart("/l", false) }));
        Assert.DoesNotContain("media-tools", Render(new MediaCard("T", "/m") { MenuItems = [] }));
        Assert.Contains("class=\"media-body media-plate card\" id=\"m-7\"", Render(new MediaCard("T", "/m") { Id = "m-7" }));
        Assert.DoesNotContain(" id=", Render(new MediaCard("T", "/m")).Replace("id=\"", "XX").Replace("XX", "id=\"").Split("class=\"media-body")[1][..40]);
        Assert.Throws<ArgumentException>(() => Render(new MediaCard("T", "/m") { Id = "A b" }));
    }

    [Fact]
    public void The_back_pill_goes_back_in_the_history_with_script_and_follows_its_address_without_it()
    {
        var html = Render(new MediaHero("T", "x") { Image = "/b.jpg", Back = "/list" });
        Assert.Contains("<b-back><a class=\"btn ghost\" href=\"/list\"", html);                           // the address stays: without script it is the way back
        var js = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "MediaBack.js"));
        Assert.DoesNotContain("document.referrer", js);                                                      // base sends no referrer: the pages note their own address
        Assert.Contains("sessionStorage", js);
        Assert.Contains("'base.lists'", js);
        Assert.Contains("isList = () => !document.querySelector('b-back')", js);                             // whatever page has no way back is a list one may come from
        Assert.Contains("navigation.traverseTo(to.key)", js);                                                // back to that very entry, at the same scroll place
        Assert.Contains("history.back()", js);
        Assert.Contains("!one.at.startsWith('//')", js);                                                     // only an address of this server
        Assert.Contains("event.metaKey || event.ctrlKey", js);                                               // a new tab follows the link
        Assert.Contains("persisted", js);                                                                    // a page restored from the cache notes itself again
        Assert.Contains("customElements.define('b-back'", js);
    }

    [Fact]
    public void A_timed_carousel_is_written_as_playing_and_the_script_restarts_the_fill_by_the_animation_name()
    {
        var timed = Render(new HeroCarousel("c", [new MediaHero("A", "x"), new MediaHero("B", "y")]) { Seconds = 8 });
        Assert.Contains("class=\"hero-carousel playing hero-s-8\"", timed);                       // playing from the first byte, the interval as a class
        Assert.Contains("class=\"hero-dot\" href=\"#c-1\" aria-current=\"true\"", timed);          // the first dot is the current one before any script
        var plain = Render(new HeroCarousel("c", [new MediaHero("A", "x"), new MediaHero("B", "y")]));
        Assert.DoesNotContain("playing", plain);
        Assert.DoesNotContain("playing", Render(new HeroCarousel("c", [new MediaHero("A", "x")]) { Seconds = 8 }));      // one slide has nothing to wait for
        var css = MediaCss();
        Assert.Contains(".hero-carousel.playing .hero-dot[aria-current=\"true\"]::after { clip-path: inset(0 100% 0 0 round 4px); animation: hero-fill", css);      // the fill grows in its groove
        Assert.Contains(".hero-carousel.playing.alt .hero-dot[aria-current=\"true\"]::after { animation-name: hero-fill-b; }", css);
        Assert.Contains("@keyframes hero-fill-b {", css);
        for (var n = 3; n <= 60; n++) Assert.Contains(".hero-s-" + n + " { --hero-interval: " + n + "s; }", css);
        var js = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "HeroCarousel.js"));
        Assert.Contains("root.classList.toggle('alt');", js);
        Assert.DoesNotContain("void root.offsetWidth", js);                                              // the class is not dropped to restart: no frame of a full bar
        Assert.Contains("if (!seconds || paused || calm.matches || !near || document.hidden) { root.classList.remove('playing'); return; }", js);
    }

    [Fact]
    public void The_info_line_has_the_kind_as_a_word_or_an_icon_then_the_year_the_genre_and_the_flags_and_the_title_has_a_tooltip()
    {
        var html = Render(new MediaCard("A long title", "/m") { Kind = "Anime", KindIcon = Ic.Manga, KindAsIcon = true, Year = "2023", Genre = "Action", Languages = [new LanguageFlag("de"), new LanguageFlag("en", Audio: false), new LanguageFlag("ja")], Image = "/p.jpg" });
        Assert.Contains("title=\"A long title\"", html);                                               // the full title on hover
        Assert.Contains("<span class=\"media-kindic\"><svg", html);                                    // the kind as a small icon ...
        Assert.Contains("<span class=\"sr-only\">Anime</span>", html);                                  // ... with its word for a screen reader
        Assert.True(html.IndexOf("media-yr", StringComparison.Ordinal) < html.IndexOf("media-genre", StringComparison.Ordinal));
        Assert.True(html.IndexOf("media-genre", StringComparison.Ordinal) < html.IndexOf("media-langs", StringComparison.Ordinal));
        Assert.Contains("<span class=\"media-yr\">2023</span><span class=\"media-genre\">\u00b7 Action</span><span class=\"media-langs\">\u00b7 <span class=\"lang-flags\">", html);      // no dot after an icon
        Assert.Equal(2, Count(html, "<span class=\"lang-flag\"") + Count(html, "<span class=\"lang-flag subtitles\""));                                               // at most two flags
        Assert.Contains("lang-flag subtitles", html);                                                    // the second one is subtitles only
        var word = Render(new MediaCard("T", "/m") { Kind = "Anime", Year = "2023", Genre = "Action" });
        Assert.Contains("<span>Anime</span><span class=\"media-yr\">\u00b7 2023</span><span class=\"media-genre\">\u00b7 Action</span>", word);
        Assert.DoesNotContain("media-kindic", word);
        Assert.DoesNotContain("media-langs", word);
        Assert.Contains("lang-flags", Render(new MediaCard("T", "/m") { Languages = [new LanguageFlag("de")], Language = "DE" }));      // the flags win over the old text
        Assert.DoesNotContain("#globe", Render(new MediaCard("T", "/m") { Languages = [new LanguageFlag("de")], Language = "DE" }));
        var css = MediaCss();
        Assert.Contains("@container (max-width: 155px) { .media-card.slim .media-genre { display: none; } }", css);            // the genre drops first
        Assert.Contains("@container (max-width: 103px) { .media-card.slim :is(.media-langs, .media-lang) { display: none; } }", css);   // then the languages
        Assert.Contains("@container (max-width: 57px) { .media-card.slim .media-yr { display: none; } }", css);              // then the year
    }

    [Fact]
    public void Availability_is_a_round_sign_whose_ring_is_how_much_is_there_and_the_percent_is_checked()
    {
        string Mark(MediaAvailability a, int? percent = null) { var h = Render(new MediaCard("T", "/m") { Availability = a, AvailabilityPercent = percent }); return h[h.IndexOf("class=\"media-mark", StringComparison.Ordinal)..h.IndexOf("</span>", h.IndexOf("class=\"media-mark", StringComparison.Ordinal), StringComparison.Ordinal)]; }
        var have = Mark(MediaAvailability.Have);
        Assert.StartsWith("class=\"media-mark have\"", have);
        Assert.DoesNotContain("media-ring", have);                                                  // a full disc with a tick
        Assert.Contains("#check", have);
        var partial = Mark(MediaAvailability.Partial, 40);
        Assert.StartsWith("class=\"media-mark partial\"", partial);
        Assert.Contains("stroke-dasharray=\"40 100\"", partial);
        Assert.DoesNotContain("<use", partial);                                                     // the ring alone is the sign
        Assert.Contains("aria-label=\"Partly available (40 %)\"", partial);
        var busy = Mark(MediaAvailability.Downloading, 70);
        Assert.StartsWith("class=\"media-mark busy\"", busy);
        Assert.Contains("stroke-dasharray=\"70 100\"", busy);
        Assert.Contains("#arrow-down", busy);
        var searching = Mark(MediaAvailability.Searching);
        Assert.StartsWith("class=\"media-mark searching\"", searching);
        Assert.Contains("stroke-dasharray=\"25 100\"", searching);                                  // a quarter that turns (the rule animates the ring)
        Assert.Contains("#search", searching);
        var asked = Mark(MediaAvailability.Requested);
        Assert.StartsWith("class=\"media-mark asked\"", asked);
        Assert.DoesNotContain("media-ring", asked);                                                  // no ring
        Assert.Contains("#clock", asked);
        Assert.DoesNotContain("media-ring-arc", Mark(MediaAvailability.Downloading));               // a download with no percent: the track only
        foreach (var none in new[] { MediaAvailability.Requestable, MediaAvailability.Missing }) Assert.DoesNotContain("media-mark", Render(new MediaCard("T", "/m") { Availability = none }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityPercent = 101 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Downloading, AvailabilityPercent = -1 }));
        var css = MediaCss();
        foreach (var tone in new[] { "have { --tone: var(--have); --sign: var(--on-have); }", "partial { --tone: var(--partly); --sign: var(--on-partly); }", "busy { --sign: var(--accent-ink); }", "searching { --sign: var(--info); }" }) Assert.Contains(":is(.media-mark, .media-state)." + tone, css);
        Assert.Contains("@keyframes media-bob { 50% { translate: 0 1px; } }", css);                          // the arrow never leaves its circle
        Assert.Contains("@media (prefers-reduced-motion: reduce) { .searching .media-ring, .busy > * > .media-ring + .icon { animation: none; } .media-mark-words { transition: none; } }", css);
        Assert.Contains("@media (max-width: 599px) { .media-mark-words { display: none; } }", css);          // a phone keeps the sign only
    }

    [Fact]
    public void The_card_is_two_blobs_and_the_carousel_glass_has_a_lift()
    {
        var css = MediaCss();
        Assert.Contains(":root .media-card .media-plate.card { --pad-card: 0; display: grid; grid-template-columns: minmax(0, 1fr); align-content: start; gap: var(--s1); padding: 0; border: 0; background: none; box-shadow: none;", css);     // the wrapper has no plate look
        Assert.Matches(@"\.media-plate > \.media-pic \{[^}]*border-radius: var\(--r-card\); box-shadow: var\(--raised\); \}", css);                  // the cover is a plate of its own
        Assert.Matches(@"\.media-pill \{[^}]*border-radius: var\(--r-m\); background: var\(--surface\); box-shadow: var\(--raised\);", css);         // the lower part is another one
        Assert.Contains(".media-foot .meter { height: 4px;", css);
        Assert.Contains(".media-foot:has(> .meter-row) { padding-bottom: calc(var(--s2) + 4px + var(--s2)); }", css);       // the line stands above the bar
        // the banner's controls are one family of raised glass: the arrows and the pill as high as each other, the pause a white key on the pill, no dark spot and no shadow of their own
        foreach (var part in new[] { @"\.hero-controls > a\.btn:not\(\.top-act\) \{", @"\.hero-pill \{" }) Assert.Matches(@":where\(\.hero-carousel:not\(\.thin\)\) " + part + @"[^}]*background: var\(--glass-face\);", css);
        Assert.Matches(@"\.hero-pill \{[^}]*box-shadow: var\(--raised-glass\);", css);
        Assert.Matches(@"\.hero-pill > \.btn\.hero-pause:not\(\.top-act\) \{[^}]*--btn-edge: var\(--raised-small\);", css);
        Assert.Contains(".hero-controls > a.btn:not(.top-act) .icon { width: 18px; height: 18px; }", css);
        Assert.Contains("background: var(--accent); background-image: none; box-shadow: none; }", css);                                              // a flat bar
    }

    [Fact]
    public void The_count_of_a_partial_title_is_checked_and_its_words_come_out_of_the_tag_on_hover()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (3, 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (13, 12) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (-1, 12) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (0, -2) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (9, 8) }));
        var card = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (8, 12) });
        Assert.Contains("<span class=\"media-mark-words\">8 / 12</span>", card);              // the words are in the tag (the tag widens on hover)
        Assert.Contains("stroke-dasharray=\"66 100\"", card);                                                       // the ring is that share
        Assert.Contains("class=\"media-mark-ic\"", card);
        var item = Render(new MediaItem("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (0, 12) });
        Assert.Contains("0 / 12", item);
        Assert.DoesNotContain("media-ring-arc", item);                                                               // 0 of 12: the track only
        Assert.Contains(">44 %<", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityPercent = 44 }));     // no count: the percent
        Assert.Contains("<span class=\"media-mark-words\">Downloading \u00b7 40 %</span>", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Downloading, AvailabilityPercent = 40 }));
        Assert.Contains("<span class=\"media-mark-words\">Searching</span>", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Searching }));
        var css = MediaCss();
        Assert.Contains(".media-mark-words { min-width: 0; max-width: 0; overflow: hidden; text-overflow: ellipsis; line-height: 1.3; opacity: 0; transition: max-width 0.25s var(--ease)", css);
        Assert.Contains(".media-card:is(:hover, :focus-within) .media-mark-words { max-width: 14rem;", css);
    }

    [Fact]
    public void The_requestable_plus_is_a_key_like_the_play_key_with_the_same_hover_and_both_grow_with_the_cover()
    {
        var plus = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Requestable, CoverHref = "/p" });
        var play = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, CoverHref = "/p" });
        Assert.Contains("<span class=\"media-plus\" role=\"img\"", plus);
        Assert.Contains("<span class=\"media-play\" aria-hidden=\"true\"><span><svg", play);        // the same shape: a wrapper, a round span, the icon
        Assert.Contains("<span><svg", plus[plus.IndexOf("media-plus", StringComparison.Ordinal)..]);
        var css = MediaCss();
        Assert.Contains(":is(.media-play, .media-plus, .media-key) > span { display: grid; place-items: center; width: var(--tool); aspect-ratio: 1; border-radius: 50%; background: var(--own); color: var(--accent-ink); box-shadow: var(--raised);", css);      // as large as the heart, one white key of the look
        Assert.Contains(".media-pic > :is(.media-plus, .media-play, .media-key) { position: absolute; inset: auto 0 0;", css);      // in the lower corner: nothing stands in the middle of a picture
        Assert.Contains("transition: scale 0.2s var(--ease); }", css);
        Assert.Contains(".media-pic > .media-cover:is(:hover, :focus-visible) ~ :is(.media-play, .media-plus, .media-key) > span { scale: 1.08; --own: var(--accent); color: var(--on-accent); }", css);
        Assert.Contains("(.media-play, .media-plus, .media-key) > span { scale: none; } }", css.Replace(":is", "").Replace("  ", " ").Replace("~ (", "~ ("));    // no scale under reduced motion
    }

    [Fact]
    public void In_select_mode_the_check_box_is_in_a_label_that_covers_the_plate_so_a_tap_anywhere_ticks_it()
    {
        var html = Render(new MediaCard("T", "/m") { SelectName = "pick", Value = "7", Selecting = true, Selected = true, CoverHref = "/p" });
        Assert.Contains("class=\"media-card media-split selecting\"", html);
        var plate = html[html.IndexOf("class=\"media-body media-plate card\"", StringComparison.Ordinal)..];
        Assert.Contains("<label class=\"media-pick\"><input type=\"checkbox\" name=\"pick\" value=\"7\" checked aria-label=\"Choose T\"></label>", plate);
        Assert.True(plate.IndexOf("</label>", StringComparison.Ordinal) > plate.IndexOf("class=\"media-pill\"", StringComparison.Ordinal));        // the last child of the plate, after the cover and the title
        Assert.Equal(1, Count(html, "<input type=\"checkbox\""));
        Assert.DoesNotContain("<label", Render(new MediaCard("T", "/m")));                                            // no select name: no label
        Assert.DoesNotContain("media-pick", Render(new MediaCard("T", "/m") { Heart = new MediaHeart("/l", false) }));
        var css = MediaCss();
        Assert.Contains(".media-body { position: relative;", css);
        Assert.Contains(".media-pick { position: absolute; z-index: 3; top: var(--s2); inset-inline-start: var(--s2); width: 20px; height: 20px; }", css);     // otherwise as big as the box
        Assert.Contains(".selecting .media-pick { inset: 0; width: auto; height: auto; cursor: pointer; }", css);                                              // select mode: the whole plate
        Assert.Contains(".selecting .media-pick > input { inset: var(--s2) auto auto var(--s2); width: 20px; height: 20px; }", css);                           // the box keeps its place
        Assert.Contains(".media-card:has(.media-pick > input:checked) > .media-plate > .media-pic { box-shadow: var(--raised-ticked); }", css);  // a ticked card has a ring
        Assert.Contains(".media-pick > input:focus-visible { outline: 2px solid var(--accent-ink); outline-offset: 2px; }", css);
        Assert.Contains(".media-card:is(:hover, :focus-within, .selecting) .media-pick > input, .media-pick > input:checked { opacity: 1; }", css);        // the hover rule that shows the box stays
    }

    [Fact]
    public void Every_icon_the_media_parts_use_is_in_the_sprite() =>
        Assert.All(new[] { "play", "heart", "book", "video", "gamepad", "headphones", "star", "right", "left", "external", "x", "pause", "manga", "novel" }, i => Assert.True(IconSprite.Has(i), i));

    [Fact]
    public void A_cover_post_is_one_form_with_its_fields_and_one_named_button_and_no_link_cover()
    {
        var html = Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Requestable, CoverPost = new MediaPost("/request", ("id", "7"), ("kind", "film")), CoverKey = "media.cover.play" });
        Assert.Contains("class=\"media-card media-split\"", html);
        Assert.Equal(1, Count(html, "<form"));
        Assert.Contains("<form class=\"media-cover\" method=\"post\" action=\"/request\">", html);
        Assert.Contains("<input type=\"hidden\" name=\"id\" value=\"7\"><input type=\"hidden\" name=\"kind\" value=\"film\">", html);
        Assert.Equal(1, Count(html, "<button"));
        Assert.Contains("<button class=\"media-cover-key\" type=\"submit\" aria-label=\"Play T\"></button></form><span class=\"media-plus\"", html);      // the plus is the sibling after the cover, as with a link
        Assert.DoesNotContain("<a class=\"media-cover\"", html);
        Assert.Contains("media-play", Render(new MediaCard("T", "/m") { Availability = MediaAvailability.Have, CoverPost = new MediaPost("/play") }));
        Assert.Throws<InvalidOperationException>(() => Render(new MediaCard("T", "/m") { CoverHref = "/p", CoverPost = new MediaPost("/r") }));
    }

    [Fact]
    public void A_cover_post_escapes_the_title_and_the_field_values()
    {
        var html = Render(new MediaCard("A <b> \"c\"", "/m") { CoverPost = new MediaPost("/r?x=1&y=2", ("title", "<script>\"")) });
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("value=\"&lt;script&gt;&quot;\"", html);
        Assert.Contains("aria-label=\"Play A &lt;b&gt; &quot;c&quot;\"", html);
        Assert.Contains("action=\"/r?x=1&amp;y=2\"", html);
    }

    [Fact]
    public void The_button_cover_has_the_link_covers_box_and_no_button_chrome()
    {
        var css = MediaCss();
        Assert.Contains(".media-cover { position: absolute; inset: 0; z-index: 1; border-radius: inherit; }", css);      // the link and the form lie in the same place
        Assert.Contains(".media-cover > .media-cover-key { display: block; width: 100%; height: 100%; margin: 0; padding: 0; border: 0; border-radius: inherit; background: none; box-shadow: none; }", css);
        Assert.Contains(".media-cover > .media-cover-key:focus-visible { outline: 2px solid var(--accent-ink); outline-offset: 2px; }", css);      // the link cover's ring
        Assert.Contains(".media-pic > form.media-cover:has(:focus-visible) ~ :is(.media-play, .media-plus, .media-key) > span, ", css);      // the key fills on keyboard focus too
    }

    [Fact]
    public void A_row_and_a_list_can_name_their_inner_list_for_the_pager()
    {
        Assert.Contains("<ul class=\"media-list\" id=\"all-films\">", Render(new MediaRow(new MediaCard("A", "/a")) { ListId = "all-films" }));
        Assert.Contains("<ul class=\"media-items\" id=\"all-films\">", Render(new MediaItemList(new MediaItem("A", "/a")) { ListId = "all-films" }));
        Assert.Contains("<ul class=\"media-list\">", Render(new MediaRow(new MediaCard("A", "/a"))));
        Assert.Throws<ArgumentException>(() => Render(new MediaRow() { ListId = "A b" }));
        Assert.Throws<ArgumentException>(() => Render(new MediaItemList() { ListId = "" }));
    }

    [Fact]
    public void A_tab_can_have_the_persons_own_words_escaped_instead_of_a_key()
    {
        var link = new NavLink("/c/1", "") { Text = "Mine <b> & co" };
        foreach (var html in new[] { Render(new Capsule("t.tabs", link)), Render(new Tabs("t.tabs", link)) })
        {
            Assert.Contains("Mine &lt;b&gt; &amp; co", html);
            Assert.DoesNotContain("<b>", html);
        }
    }

    [Fact]
    public void The_rhythm_of_a_media_page_gives_no_margin_to_what_lies_over_the_page()
    {
        var css = MediaCss();
        var rule = System.Text.RegularExpressions.Regex.Match(css, @"> \* \+ :not\(:where\(([^)]*)\)\) \{ margin-top: var\(--s3\); \}");
        Assert.True(rule.Success);
        Assert.All(new[] { "dialog", "[popover]", ".quick-sheet", ".side-panel", ".sheet-scrim", ".dd-scrim", ".full-window", ".dv-full", ".toasts", ".status-lines" }, x => Assert.Contains(x, rule.Groups[1].Value.Split(", ")));
        Assert.DoesNotContain("> * + * { margin-top", css);
    }

    [Fact]
    public void A_sized_grid_shows_more_covers_never_larger_ones_and_a_phone_fills_its_width()
    {
        var css = MediaCss();
        Assert.Contains(".media-row.sized .media-wrap > .media-list { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(var(--card-w), 100%), 1fr)); }", css);
        Assert.Contains(".media-row.sized .media-wrap > .media-list:has(.ranked) { grid-template-columns: repeat(auto-fill, minmax(min(var(--pair), 100%), 1fr)); }", css);
        // from 600 px up a cover has one width and only the gaps take what is left; the largest is smaller where fewer than three would stand beside each other
        Assert.Contains(".media-row.sized .media-wrap > .media-list { grid-template-columns: repeat(auto-fill, min(var(--card-w), (100% - 2 * var(--s3)) / 3)); justify-content: space-between; }", css);
        Assert.Contains(".media-row.sized .media-wrap > .media-list:has(.ranked) { grid-template-columns: repeat(auto-fill, min(var(--pair), 100%)); }", css);
        Assert.Contains(".media-row.sized .media-list > li { flex: 0 0 var(--card-w); }", css);
    }

    [Fact]
    public void A_library_says_only_what_is_there_in_part()
    {
        var whole = Render(new MediaCard("A", "/a") { Availability = MediaAvailability.Have, HaveUnsaid = true, CoverHref = "/play/1" });
        Assert.DoesNotContain("media-mark", whole);
        Assert.Contains("media-play", whole);
        Assert.Contains("media-mark", Render(new MediaCard("A", "/a") { Availability = MediaAvailability.Partial, HaveUnsaid = true }));
    }

    [Fact]
    public async Task Only_a_picture_the_browser_cannot_show_is_lost()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-media-picture-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Media", "MediaPicture.js"), Path.Combine(dir.FullName, "MediaPicture.js"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "glide.js"), Path.Combine(dir.FullName, "glide.js"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "dom.js"), Path.Combine(dir.FullName, "dom.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "media-picture.test.mjs"), Path.Combine(dir.FullName, "media-picture.test.mjs"));
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "media-picture.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
