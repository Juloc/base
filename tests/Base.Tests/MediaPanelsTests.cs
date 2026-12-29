using Base.Ui;

namespace Base.Tests;

/// <summary>The parts under the head of a title: facts in groups, the people, things one can take, volumes that open in place, how an account agrees, and the two fixes at a media row and a tab panel.</summary>
public class MediaPanelsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.play", "Play"), ("media.cover.play", "Play {title}"), ("media.more", "More"), ("media.less", "Less"), ("media.progress", "Progress"), ("media.episode.read", "Read"), ("media.state.have", "Available"), ("media.state.missing", "Not available"), ("media.avail.have", "Available"),
        ("media.avail.missing", "Not available"), ("media.sync.same", "The same"), ("media.sync.differs", "Different"), ("media.stepper.less", "One less"), ("media.stepper.more", "One more"), ("media.all", "All")));

    [Fact]
    public void Facts_stand_in_groups_and_an_empty_group_is_not_written()
    {
        var html = Render(new FactGroups(new FactGroup(Ic.Star, "media.play", ("media.more", new RatingValue("7,9", "A <b>"))), new FactGroup(Ic.Globe, "media.less")));
        Assert.Single(html.Split("class=\"fact-group\"")[1..]);
        Assert.Contains("A &lt;b&gt;", html);
        Assert.Equal("", Render(new FactGroups(new FactGroup(Ic.Globe, "media.less"))));
    }

    [Fact]
    public void People_have_their_picture_or_initials_and_lead_to_their_page()
    {
        var html = Render(new MediaPeople(new PeopleGroup("media.play", Ic.Users, new MediaCredit("Ada <b>", "The <i>", "/p.jpg", "/person/2"), new MediaCredit("Ben", "Himself"))));
        Assert.Contains("<a class=\"mp-one\" href=\"/person/2\">", html);
        Assert.Contains("Ada &lt;b&gt;", html);
        Assert.Contains("The &lt;i&gt;", html);
        Assert.Contains("src=\"/p.jpg\"", html);
        Assert.Equal("", Render(new MediaPeople(new PeopleGroup("media.play", Ic.Users))));
    }

    [Fact]
    public void Two_columns_can_close_in_one_line_and_an_overview_shows_its_people_in_one_row()
    {
        var html = Render(new PanelCols([new MediaPeople(new PeopleGroup("media.play", Ic.Users, new MediaCredit("Ada", "The captain"))) { OneRow = true }], [new Text("facts")]) { Level = true });
        Assert.Contains("class=\"panel-cols-grid level\"", html);
        Assert.Contains("class=\"media-people faces one-row\"", html);
    }

    [Fact]
    public void A_thing_one_can_take_has_one_key_and_says_whether_it_is_here()
    {
        var html = Render(new TakeGrid(new TakeCard("E <b>") { Availability = MediaAvailability.Have, Progress = 32, ProgressText = "32 %", Key = new LinkButton("/Read/1", "media.play", true), Current = true }, new TakeCard("B") { Availability = MediaAvailability.Missing }));
        Assert.Contains("E &lt;b&gt;", html);
        Assert.Contains("class=\"take current\"", html);
        Assert.Contains("class=\"take gone\"", html);
        Assert.Contains("href=\"/Read/1\"", html);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new TakeCard("x") { Progress = 101 }));
    }

    [Fact]
    public void The_open_volume_has_its_panel_right_after_it_and_says_that_it_is_open()
    {
        var html = Render(new VolumeShelf(new Volume("Volume 1", "/t?v=1") { State = EpisodeState.Seen, Panel = [new Text("closed")] }, new Volume("Volume 2", "/t?v=-1") { Open = true, Id = "v2", Panel = [new PanelHead("Volume 2", null, null)] }, new Volume("Volume 3", "/t?v=3")));
        Assert.DoesNotContain("closed", html);
        Assert.Contains("aria-expanded=\"true\"", html);
        Assert.Single(html.Split("volume-panel")[1..]);
        Assert.True(html.IndexOf("Volume 2", StringComparison.Ordinal) < html.IndexOf("volume-panel", StringComparison.Ordinal) && html.IndexOf("volume-panel", StringComparison.Ordinal) < html.IndexOf("Volume 3", StringComparison.Ordinal));
    }

    [Fact]
    public void A_press_row_and_a_stepper_are_plain_controls_of_their_form()
    {
        var html = Render(new Form("/x", new PressRow("score", "media.play", "8", [("7", "7"), ("8", "8")]), new FormStepper("n", "media.more", FormState.Empty, 0, 25, 14) { After = "of <25>" }));
        Assert.Contains("name=\"score\" value=\"8\" aria-pressed=\"true\"", html);
        Assert.Contains("name=\"score\" value=\"7\" aria-pressed=\"false\"", html);
        Assert.Contains("max=\"25\"", html);
        Assert.Contains("of &lt;25&gt;", html);
    }

    [Fact]
    public void Two_places_are_compared_line_by_line()
    {
        var html = Render(new SyncTable("Here", "There", new SyncRow("media.play", "15", "14", false), new SyncRow("media.more", "a", "a", true)));
        Assert.Single(html.Split("class=\"differs\"")[1..]);
    }

    [Fact]
    public void A_row_measures_its_arrows_again_when_its_cards_get_a_width()
    {
        // both arrows stayed off for good when the row arrived later (Deferred) or stood under the window
        Assert.Contains("ResizeObserver", Repo.Read("src", "Base.Ui", "Components", "Media", "MediaRow.js"));
    }

    [Fact]
    public void The_number_of_a_song_can_play_it_while_the_row_leads_to_the_song()
    {
        var html = Render(new TrackList(new Track("1", "Low <b>", "/title/7#u1", "2:41") { Play = new MediaPost("/person/3/play", ("start", "1\"")) }, new Track("2", "Night Ferry", "/title/7#u2", "3:15")));
        Assert.Matches("<form[^>]*track-play", html);
        Assert.Contains("action=\"/person/3/play\"", html);
        Assert.Contains("name=\"start\" value=\"1&quot;\"", html);
        Assert.Matches("<button class=\"episode-no\" type=\"submit\" aria-label=\"[^\"]*Low &lt;b&gt;", html);
        Assert.Contains("href=\"/title/7#u1\"", html);
        Assert.Single(html.Split("<button class=\"episode-no\"")[1..]);     // without a play post the number is a sign, not a key
    }
}
