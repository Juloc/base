using Base.Ui;

namespace Base.Tests;

/// <summary>PictureTiles, SongSheet, StepStage and KeepAwake (decision 931): what they write, what they encode and refuse, and the steps without script.</summary>
public class CirclePartsTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("stepstage.of", "{n} of {total}"), ("stepstage.back", "Back"), ("stepstage.next", "Next"),
        ("stepstage.close", "Close"), ("stepstage.steps", "Steps"), ("keepawake.on", "Screen stays on"));

    private static string Render(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), Words);

    private static int Count(string html, string what) => html.Split(what).Length - 1;

    [Fact]
    public void Tiles_encode_their_words_and_load_their_pictures_lazily()
    {
        var html = Render(new PictureTiles(new PictureTile("/a?x=1&y=2", "/p.svg", "<b>\"T\"", "<i>L")));
        Assert.Contains("href=\"/a?x=1&amp;y=2\"", html);
        Assert.Contains("<b>&lt;b&gt;&quot;T&quot;</b>", html);
        Assert.Contains("&lt;i&gt;L", html);
        Assert.DoesNotContain("<i>", html);
        Assert.Contains("alt=\"\" loading=\"lazy\" decoding=\"async\"", html);
        Assert.DoesNotContain("style=", html);
        Assert.Equal("", Render(new PictureTiles()));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("//example.com/a")]
    public void Addresses_with_another_scheme_are_refused(string address)
    {
        Assert.Throws<ArgumentException>(() => new PictureTiles(new PictureTile(address, "/p.svg", "T", "L")));
        Assert.Throws<ArgumentException>(() => new PictureTiles(new PictureTile("/a", address, "T", "L")));
        Assert.Throws<ArgumentException>(() => new StepStage(address, "/x", null, new StageStep("S", new PictureTiles())));
        Assert.Throws<ArgumentException>(() => new StepStage("/x", address, null, new StageStep("S", new PictureTiles())));
    }

    [Fact]
    public void A_picture_of_another_server_a_missing_title_and_a_bad_stage_address_are_refused()
    {
        var step = new StageStep("S", new PictureTiles());
        Assert.Throws<ArgumentException>(() => new PictureTiles(new PictureTile("/a", "https://example.com/p.jpg", "T", "L")));
        Assert.Throws<ArgumentException>(() => new PictureTiles(new PictureTile("/a", "/p.svg", " ", "L")));
        Assert.Throws<ArgumentException>(() => new StepStage("/x#a", "/y", null, step));
        Assert.Throws<ArgumentException>(() => new StepStage("/x?step=2", "/y", null, step));
        Assert.Throws<ArgumentException>(() => new StepStage("/x", "/y", null));
        Assert.Throws<ArgumentException>(() => new StepStage("/x", "/y", null, new StageStep(" ", new PictureTiles())));
    }

    private static SongSheet Song(params SongPart[] line) => new([new SongSection("V", [line])]);

    [Fact]
    public void A_chord_is_an_attribute_of_its_syllable_and_the_words_stand_once_for_a_reader()
    {
        var html = Render(Song(new("C", "Al"), new(null, "le "), new(null, "mei"), new(null, "ne "), new("G7", "Ent")));
        Assert.Contains("<span class=\"sr-only song-said\">Alle meine Ent</span><span aria-hidden=\"true\">", html);
        Assert.Contains("<span class=\"song-word\"><span class=\"song-syl\" data-chord=\"C\">Al</span><span class=\"song-syl\">le</span></span> meine <span class=\"song-word\"><span class=\"song-syl\" data-chord=\"G7\">Ent</span></span></span></p>", html);
    }

    [Fact]
    public void A_piece_of_several_words_keeps_its_chord_on_the_first_and_a_chord_without_words_has_a_gap()
    {
        var html = Render(Song(new("C", "one two "), new("F", "")));
        Assert.Contains("data-chord=\"C\">one</span></span> two ", html);
        Assert.Contains("<span class=\"song-syl song-gap\" data-chord=\"F\"></span>", html);
    }

    [Fact]
    public void Titles_chords_and_words_are_encoded()
    {
        var html = Render(new SongSheet([new SongSection("<t>", [[new("\"><x", "<w>&")], [new(null, "<plain>")]])]));
        Assert.Contains("<h3 class=\"song-title\">&lt;t&gt;</h3>", html);
        Assert.Contains("data-chord=\"&quot;&gt;&lt;x\"", html);
        Assert.Contains("&lt;w&gt;&amp;", html);
        Assert.Contains("<p class=\"song-line\">&lt;plain&gt;</p>", html);
        Assert.DoesNotContain("<w>", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void Without_chords_a_line_is_plain_words_and_no_chord_is_written()
    {
        var html = Render(new SongSheet([new SongSection(null, [[new("C", "Al"), new("F", "le")]])]) { ShowChords = false, Stage = true });
        Assert.Contains("<p class=\"song-line\">Alle</p>", html);
        Assert.Contains("song-sheet song-stage", html);
        Assert.DoesNotContain("data-chord", html);
        Assert.DoesNotContain("<h3", html);
    }

    private static StepStage Stage(string? step, string address = "/play") =>
        new(address, "/songs", step, new StageStep("Song", Song(new SongPart(null, "first"))), new StageStep("<Game>", Song(new SongPart(null, "second"))), new StageStep("End", Song(new SongPart(null, "third"))));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("x", 1)]
    [InlineData("0", 1)]
    [InlineData("-7", 1)]
    [InlineData("2", 2)]
    [InlineData("3", 3)]
    [InlineData("99", 3)]
    [InlineData("9999999999", 3)]
    public void A_step_out_of_range_shows_the_nearest_one(string? step, int shown)
    {
        var html = Render(Stage(step));
        Assert.Contains($"<span class=\"stage-count\" role=\"status\">{shown} of 3 · ", html);
        Assert.Equal(2, Count(html, "class=\"stage-step\" aria-label=") - 1);
        var sections = html.Split("<section class=\"stage-step\"")[1..];
        for (var i = 0; i < 3; i++) Assert.Equal(i + 1 != shown, sections[i][..sections[i].IndexOf('>')].Contains(" hidden"));
    }

    [Fact]
    public void Back_and_next_are_links_to_the_steps_beside_and_dead_at_the_ends()
    {
        var first = Render(Stage("1"));
        Assert.Contains("class=\"btn neutral lg stage-back\" role=\"link\" aria-disabled=\"true\"", first);
        Assert.Contains("class=\"btn go lg stage-next\" href=\"/play?step=2\"", first);
        var middle = Render(Stage("2", "/play?set=a&b=1"));
        Assert.Contains("href=\"/play?set=a&amp;b=1&amp;step=1\"", middle);
        Assert.Contains("href=\"/play?set=a&amp;b=1&amp;step=3\"", middle);
        Assert.Contains("2 of 3 · &lt;Game&gt;", middle);
        Assert.Contains("aria-label=\"&lt;Game&gt;\"", middle);
        Assert.Contains("class=\"btn go lg stage-next\" role=\"link\" aria-disabled=\"true\"", Render(Stage("3")));
        Assert.Contains("href=\"/songs\"", first);
        Assert.Contains("<b-keepawake", first);
    }

    [Fact]
    public void The_awake_tag_is_written_hidden()
    {
        var html = Render(new KeepAwake());
        Assert.StartsWith("<b-keepawake class=\"keep-awake\"><span class=\"awake-tag\" hidden>", html);
        Assert.Contains("<span class=\"badge ok\">", html);
        Assert.EndsWith("</span> </span></b-keepawake>", html);
        Assert.Contains("Screen stays on</span>", html);
    }
}
