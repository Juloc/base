using Base.Ui;

namespace Base.Tests;

/// <summary>The media parts (MediaCard, MediaRow, RankList, MediaHero, MediaKindBar): one link per card, real buttons with their state, escaped data, no style attribute (SEC-02), the kit's own parts reused.</summary>
public class MediaPartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.all", "See all"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.menu", "More"), ("media.select", "Choose {title}"), ("media.progress", "Progress"),
        ("media.kind.label", "Kinds"), ("media.kind.watch", "Watch"), ("media.kind.anime", "Anime"), ("media.kind.read", "Read"), ("media.kind.listen", "Listen"), ("media.kind.play", "Play"), ("t.go", "Go")));

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static MediaCard Full() => new("Harbour <b>", "/m/1") { Image = "/p/1.jpg", Kind = "Series", Year = "2024", Overlay = "S1 E7", Progress = 40, Heart = new MediaHeart("/like", false, ("id", "1")), SelectName = "pick", Value = "1", Rank = 3,
        MenuItems = [MenuItem.Link(null, "/x", text: "Add")] };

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
    public void Every_icon_the_media_parts_use_is_in_the_sprite() =>
        Assert.All(new[] { "play", "heart", "book", "video", "gamepad", "headphones", "star", "right" }, i => Assert.True(IconSprite.Has(i), i));
}
