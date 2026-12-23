using Base.Ui;

namespace Base.Tests;

/// <summary>The parts of a details page: the tray with its tabs (TabPanel), the seasons (SeasonTabs), the menu of an episode, the slim row, the head without a picture, the block of facts and the people.</summary>
public class TitlePartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.play", "Play"), ("media.more", "More"), ("media.less", "Less"), ("media.progress", "Progress"), ("media.preview.trailer", "Trailer"), ("common.back", "Back"), ("media.episode.menu", "Actions"), ("media.episode.about", "More about {title}"),
        ("media.episode.seen", "Seen"), ("media.episode.read", "Read"), ("media.episode.heard", "Heard"), ("media.episode.new", "New"), ("media.episode.missing", "Missing"), ("media.episode.unseen", "Not seen"), ("media.episode.unheard", "Not heard"), ("media.episode.up_to", "Up to here")));

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static Tabs Bar() => new("media.more", new NavLink("/t", "", true) { Text = "Episodes" }, new NavLink("/t?tab=over", "", false) { Text = "A <b>" });

    [Fact]
    public void Tabs_and_what_they_show_are_one_named_part()
    {
        var html = Render(new TabPanel(Bar(), new Text("inside")) { Name = "units" });
        Assert.StartsWith("<section class=\"tab-panel\" data-swap=\"units\"><nav class=\"tabbar swipe\"", html);
        Assert.Contains("href=\"/t\" aria-current=\"page\"", html);
        Assert.Contains("A &lt;b&gt;", html);
        Assert.Matches("</nav><div class=\"tab-panel-body stack\">inside</div><b-tabs></b-tabs></section>$", html);
        // without a name every link loads the page; without tabs it is the tray alone
        var plain = Render(new TabPanel(null, new Text("inside")));
        Assert.Equal("<section class=\"tab-panel\"><div class=\"tab-panel-body stack\">inside</div></section>", plain);
        Assert.Throws<ArgumentException>(() => Render(new TabPanel(null) { Name = "No Name" }));
    }

    [Fact]
    public void A_season_says_how_far_the_person_is_and_many_seasons_become_small_plates()
    {
        var few = Render(new SeasonTabs("media.more", new SeasonTab("/s1", "Season 1", false, 12, 12, "1"), new SeasonTab("/s2", "Season <2>", true, 3, 12, "2"), new SeasonTab("/s3", "Season 3", false, 0, 13, "3", "New \u00b7 13 episodes"), new SeasonTab("/s4", "Season 4", false, 0, 0, "4")));
        Assert.Contains("class=\"season-tab done\" href=\"/s1\"", few);
        Assert.Equal(1, Count(few, "seen-sign"));
        Assert.Contains("<span>Seen</span>", few);
        Assert.Contains("class=\"season-tab begun\" href=\"/s2\" aria-current=\"true\"", few);
        Assert.Contains("Season &lt;2&gt;", few);
        Assert.Contains("3 / 12", few);
        Assert.Equal(1, Count(few, "class=\"meter-row"));                // only a begun one has a bar
        Assert.Contains("New \u00b7 13 episodes", few);
        Assert.Contains("<span>New</span>", few);
        Assert.DoesNotContain("season-tabs swipe many", few);

        var many = Render(new SeasonTabs("media.more", [.. Enumerable.Range(1, SeasonTabs.Many + 1).Select(n => new SeasonTab("/s" + n, "Season " + n, n == 2, n == 1 ? 8 : 0, 8, n.ToString()))]) { Word = EpisodeWord.Read });
        Assert.Contains("season-tabs swipe many", many);
        Assert.Contains("<span class=\"sr-only\">Season 9</span><span aria-hidden=\"true\">9</span>", many);      // the whole name stays for a screen reader
        Assert.Contains("<span class=\"sr-only\">Read</span>", many);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new SeasonTabs("media.more", new SeasonTab("/s", "S", false, 5, 4))));
    }

    [Fact]
    public void The_menu_of_an_episode_sends_the_form_of_its_keys()
    {
        var seen = new EpisodeSeen("/mark", ("unit", "4")) { SwapParts = ["units"] };
        var html = Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { Id = "u4", PlayHref = "/play/4", SheetHref = "/about/4", SeenPost = seen, MenuItems = [MenuItem.Link("media.play", "/play/4"), MenuItem.Submit("media.episode.seen", EpisodeSeen.Field, "true"), MenuItem.Submit("media.episode.up_to", EpisodeSeen.Field, "upto")] }));
        Assert.Equal(1, Count(html, "<form"));                             // one form for the keys and the menu
        Assert.Contains("id=\"u4-f\" method=\"post\" action=\"/mark\"", html);
        Assert.Contains("<button class=\"menu-item\" type=\"submit\" form=\"u4-f\" name=\"seen\" value=\"upto\">", html);
        Assert.Contains("class=\"row-more episode-menu\"", html);        // the panel opens in the top layer, on a phone as a sheet
        Assert.Contains("menu-row-name\">4 \u00b7 Ice</div>", html);
        Assert.Contains("class=\"episode-pic-link\" href=\"/play/4\" tabindex=\"-1\" aria-hidden=\"true\"", html);
        // the form has to be there and to have a name
        Assert.Throws<InvalidOperationException>(() => Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { Id = "u4", MenuItems = [MenuItem.Submit("media.play", "a", "b")] })));
        Assert.Throws<InvalidOperationException>(() => Render(new EpisodeGrid(new EpisodeCard("4", "Ice") { SeenPost = seen, MenuItems = [MenuItem.Submit("media.play", "a", "b")] })));
    }

    [Fact]
    public void A_slim_row_has_its_number_its_length_and_no_picture()
    {
        var html = Render(new EpisodeGrid(
            new EpisodeCard("1", "Thaw <b>") { Number = "1", Image = "/no.jpg", Facts = "3:41", PlayHref = "/play/1", State = EpisodeState.Seen, SeenPost = new EpisodeSeen("/mark") { Word = EpisodeWord.Heard } },
            new EpisodeCard("Chapter 2", "") { Aired = "5 Jan", State = EpisodeState.Missing }) { Layout = EpisodeLayout.Rows });
        Assert.Contains("episode-grid slim", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("<b>1</b>", html);
        Assert.Contains("<a class=\"episode-link\" href=\"/play/1\">Thaw &lt;b&gt;</a>", html);
        Assert.Contains("aria-label=\"Heard\"", html);
        Assert.Contains("<strong>Chapter 2</strong>", html);
        Assert.DoesNotContain("episode-keys", html);                      // the row has only its menu
    }

    [Fact]
    public void A_details_head_without_a_picture_stands_on_its_cover_and_is_never_white()
    {
        var html = Render(new MediaHero("T", "x") { Poster = "/p.jpg", PosterSources = [new(250, "/p-250.jpg"), new(500, "/p-500.jpg")], Back = "/list" });
        Assert.Contains("media-hero has-image from-cover has-back", html);
        Assert.Matches("class=\"media-bg\" aria-hidden=\"true\"><img src=\"/p-250\\.jpg\"", html);      // the smallest file: it is drawn soft
        // no cover either: the dark ground a picture waits on
        Assert.Matches("from-cover.*<div class=\"media-bg\" aria-hidden=\"true\"></div>", Render(new MediaHero("T", "x") { Tags = [new MediaTag("Book")] }));
        Assert.DoesNotContain("from-cover", Render(new MediaHero("T", "x") { Image = "/b.jpg", Poster = "/p.jpg" }));
        Assert.DoesNotContain("has-image", Render(new MediaHero("T", "x")));             // a plain banner stays the plain card
        Assert.DoesNotContain("from-cover", Render(new MediaHero("T", "x") { Compact = true, Poster = "/p.jpg" }));
    }

    [Fact]
    public void A_head_has_few_keys_and_one_more_and_may_say_what_comes_next_first()
    {
        var html = Render(new MediaHero("T <b>", "About it") { Tags = [new MediaTag("Book")], Byline = "by Ada <i>", TextLast = true, SquarePoster = true, Poster = "/p.jpg", Primary = new LinkButton("/go", "media.play", true), MenuItems = [MenuItem.Link("media.preview.trailer", "https://example.com/t") with { NewTab = true }], SwapParts = ["head"] });
        Assert.Contains("<p class=\"media-byline\">by Ada &lt;i&gt;</p>", html);
        Assert.Contains("media-hero-poster square", html);
        Assert.True(html.IndexOf("media-actions", StringComparison.Ordinal) < html.IndexOf("About it", StringComparison.Ordinal));
        Assert.Matches("<summary class=\"btn neutral\">.*<span>More</span></summary>", html);
        Assert.Contains("href=\"https://example.com/t\" target=\"_blank\" rel=\"noopener noreferrer\"", html);
        Assert.Contains("<b-swap data-parts=\"head\">", html);
        Assert.DoesNotContain("<summary class=\"btn", Render(new MediaHero("T", "x") { Primary = new LinkButton("/go", "media.play", true) }));
    }

    [Fact]
    public void Facts_as_cells_and_the_people_of_a_work()
    {
        var html = Render(new Facts(("media.play", new Text("5 <5>")), ("media.more", new Text("b"))) { Cells = true, TwoColumns = true });
        Assert.StartsWith("<dl class=\"facts cells\"><div><dt>", html);
        Assert.Contains("5 &lt;5&gt;", html);
        var people = Render(new MediaCredits(new MediaCredit("Ada <b>", "Director"), new MediaCredit("Ben", "Himself", Href: "/person/2")));
        Assert.Contains("Ada &lt;b&gt;", people);
        Assert.Contains("<a class=\"media-credit\" href=\"/person/2\">", people);
        Assert.Equal("", Render(new MediaCredits()));
    }
}
