using Base.Ui;

namespace Base.Tests;

/// <summary>The sign in the place of a missing poster in the wide head, and the main key of a bar.</summary>
public class HeadSignTests
{
    private static string Render(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), HtmlWriterTests.Texts(("common.play", "Play")));

    [Fact]
    public void A_wide_head_without_a_poster_shows_the_sign_only_when_it_has_one()
    {
        var plain = Render(new MediaHero("Evening", "") { Look = MediaHeroLook.Wide });
        Assert.Contains("no-poster", plain);
        Assert.DoesNotContain("title-head-poster", plain);
        var signed = Render(new MediaHero("Evening", "") { Look = MediaHeroLook.Wide, SquarePoster = true, PosterSign = Ic.Music });
        Assert.DoesNotContain("no-poster", signed);
        Assert.Matches("title-head-poster square\"[^>]*><svg[^>]*pic-sign", signed);
        // with a poster the sign waits for one that cannot be loaded
        Assert.Contains("data-sign=", Render(new MediaHero("Evening", "") { Look = MediaHeroLook.Wide, Poster = "/a.png", PosterSign = Ic.Music }));
    }

    [Fact]
    public void The_main_key_of_a_bar_wears_the_accent_and_the_size_of_the_bar() =>
        Assert.Contains("class=\"btn icon-only over-key go in-bar\"", Render(new OverKey("common.play", "play") { Size = OverKeySize.MainInBar }));
}
