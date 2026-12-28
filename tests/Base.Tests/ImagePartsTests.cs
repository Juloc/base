using Base.Service;
using Base.Ui;
using Base.Web.Images;
using NetVips;

namespace Base.Tests;

/// <summary>
/// Pictures only from the app's own origin (KIT-04, decision 824): the three parts (the app icon's <c>ImageHref</c>, <c>AppLead.Image</c>, <c>Gallery</c>) refuse every address that is not a path of this server, and the host's
/// re-encoder (<c>IconImage</c>) gives a square WebP of a fixed size or refuses. No database.
/// </summary>
public class ImagePartsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Foreign => new()
    {
        "https://example.com/a.png", "http://example.com/a.png", "//example.com/a.png", "/\\example.com/a.png", "javascript:alert(1)", "data:image/png;base64,AAAA", "a.png", "",
        "/a/../b.png", "/..", "/a\\b.png", "/%2e%2e/b.png", "/a%2Fb.png", "/x\n.png", "/a:b.png", "blob:https://example.com/x",
    };

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h));

    [Theory, MemberData(nameof(Foreign))]
    public void A_picture_that_is_not_a_path_of_this_server_is_refused_by_every_part(string path)
    {
        Assert.False(RequestChecks.IsOwnImagePath(path));
        Assert.Throws<ArgumentException>(() => new AppIcon("/", "App", null, path));
        Assert.Throws<ArgumentException>(() => Render(new AppLead("App") { Image = path }));
        // data from a store never makes the desk fail: a bad ImageHref of an entry is dropped and the symbol or letter is drawn
        var html = Render(new AppTile(new AppEntry("a", "App", "/a:b.svg", "/", Symbol: "check", ImageHref: path)));
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("has-img", html);
        Assert.Contains("<svg", html);
        Assert.Throws<ArgumentException>(() => new Gallery(new GalleryItem(path, "Caption")));
        Assert.Throws<ArgumentException>(() => new Gallery(new GalleryItem("/ok.png", "Caption", path)));
    }

    [Fact]
    public void An_app_icon_draws_the_apps_own_local_picture_when_it_has_no_image_href_and_the_symbol_without_one()
    {
        var html = Render(new AppIcon(new AppEntry("a", "Todo", "/desk/icons/todo.png", "/todo")));
        Assert.Contains("<span class=\"ico themed has-img\"", html);
        Assert.Contains("<img class=\"ico-img\" src=\"/desk/icons/todo.png\" alt=\"\" width=\"128\" height=\"128\"", html);
        // ImageHref wins over IconHref
        Assert.Contains("src=\"/p.webp\"", Render(new AppIcon(new AppEntry("a", "Todo", "/desk/icons/todo.png", "/todo", ImageHref: "/p.webp"))));
        // an entry WITH a known symbol keeps it unless it has its own ImageHref (the places of a host share one IconHref)
        var place = Render(new AppIcon(new AppEntry("settings", "Settings", "/icon.svg", "/settings", Symbol: "check")));
        Assert.DoesNotContain("<img", place);
        Assert.Contains("<svg", place);
        Assert.Contains("src=\"/base/app-icons/mail.svg\"", Render(new AppIcon(new AppEntry("m", "Mail", "/icon.svg", "/m", Symbol: "check", ImageHref: "/base/app-icons/mail.svg"))));
        // no picture of this server: the symbol (or letter) is the fallback
        var none = Render(new AppIcon(new AppEntry("a", "Todo", "/x", "/todo", Symbol: "check") with { IconHref = "/a/../b.svg" }));
        Assert.DoesNotContain("<img", none);
        Assert.Contains("<svg", none);
    }

    [Theory]
    [InlineData("https://other.example/icon.png")]
    [InlineData("//other.example/icon.png")]
    [InlineData("javascript:alert(1)")]
    public void An_icon_href_of_another_origin_is_never_drawn_as_a_picture(string href)
    {
        Assert.Throws<ArgumentException>(() => new AppIcon(new AppEntry("a", "Todo", href, "/todo")));
    }

    [Fact]
    public void An_image_href_that_is_too_long_or_has_a_colon_is_dropped_and_the_letter_is_drawn()
    {
        foreach (var bad in new[] { "/" + new string('a', 300) + ".png", "/a:b.png" })
        {
            var html = Render(new AppIcon(new AppEntry("a", "Todo", "/a:b.svg", "/todo", ImageHref: bad)));
            Assert.DoesNotContain("<img", html);
            Assert.Contains(">T<", html);
        }
    }

    [Fact]
    public void The_picture_of_an_icon_has_no_background_so_the_symbol_under_it_stays_visible_until_it_paints()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Styles", "legacy-late-6.css"));       // the tile's picture is on every page (decision 1083)
        var rule = System.Text.RegularExpressions.Regex.Match(css, @"\.ico > \.ico-img \{([^}]*)\}").Groups[1].Value;
        Assert.NotEmpty(rule);
        Assert.DoesNotContain("background", rule);
    }

    [Fact]
    public void A_gallery_has_a_caption_for_every_picture_and_at_most_24_pictures()
    {
        Assert.Throws<ArgumentException>(() => new Gallery(new GalleryItem("/ok.png", " ")));
        Assert.Throws<ArgumentException>(() => new Gallery(Enumerable.Range(0, Gallery.MaxItems + 1).Select(i => new GalleryItem("/p/" + i + ".png", "P")).ToArray()));
        _ = new Gallery(Enumerable.Range(0, Gallery.MaxItems).Select(i => new GalleryItem("/p/" + i + ".png", "P")).ToArray());
    }

    [Fact]
    public void The_app_tile_draws_the_picture_at_a_fixed_size_over_the_symbol_which_stays_as_the_fallback()
    {
        var html = Render(new AppTile(new AppEntry("a", "Todo", "/icon.svg", "/todo", Symbol: "check", ImageHref: "/store/icons/todo.webp")));
        Assert.Contains("<span class=\"ico themed has-img\" aria-hidden=\"true\">", html);
        Assert.Contains("<svg", html);          // the symbol is still there, under the picture
        Assert.Contains("<img class=\"ico-img\" src=\"/store/icons/todo.webp\" alt=\"\" width=\"128\" height=\"128\" loading=\"lazy\" decoding=\"async\"", html);
        var plain = Render(new AppTile(new AppEntry("a", "Todo", "/a:b.svg", "/todo", Symbol: "check")));
        Assert.DoesNotContain("<img", plain);
        Assert.DoesNotContain("has-img", plain);
        Assert.Contains("<img", Render(new AppIcon(new AppEntry("a", "Todo", "/icon.svg", "/todo", ImageHref: "/p.webp"))));
        Assert.Contains(">T<", Render(new AppIcon(new AppEntry("a", "Todo", "/icon.svg", "/todo", ImageHref: "/p.webp"))));       // the letter, when no symbol
    }

    [Fact]
    public void The_app_lead_draws_the_picture_and_keeps_the_letter()
    {
        var html = Render(new AppLead("Notes") { Image = "/store/icons/notes.webp" });
        Assert.Contains("<span class=\"app-lead\" aria-hidden=\"true\"><span class=\"ico themed has-img\"", html);
        Assert.Contains("N<img class=\"ico-img\" src=\"/store/icons/notes.webp\"", html);
    }

    [Fact]
    public void The_gallery_draws_thumbnails_with_plain_text_captions_and_every_card_is_a_link()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new Gallery(new GalleryItem("/s/1.webp", "A <b>caption</b>", "/s/1-full.webp"), new GalleryItem("/s/2.webp", "Two")).Write(ref h), HtmlWriterTests.Texts(("gallery.big", "Big"), ("gallery.prev", "Prev"), ("gallery.next", "Next"), ("common.close", "Close")));
        Assert.Contains("<ul class=\"gallery\">", html);
        Assert.Contains("<a class=\"gal-item\" href=\"/s/1-full.webp\"><img class=\"gal-img\" src=\"/s/1.webp\" alt=\"\" width=\"320\" height=\"200\" loading=\"lazy\" decoding=\"async\"", html);
        Assert.Contains("<span class=\"gal-cap\"><span>A &lt;b&gt;caption&lt;/b&gt;</span></span>", html);
        Assert.Contains("<a class=\"gal-item\" href=\"/s/2.webp\"><img class=\"gal-img\" src=\"/s/2.webp\"", html);       // without a full picture the card shows its own
        Assert.Equal("", Render(new Gallery()));
    }

    // ---- the re-encoder ----

    private static (int Width, int Height, int Bands) Read(byte[] webp)
    {
        var path = Path.Combine(Path.GetTempPath(), "iconcheck-" + Guid.NewGuid().ToString("N") + ".webp");
        File.WriteAllBytes(path, webp);
        try { using var image = Image.NewFromFile(path); return (image.Width, image.Height, image.Bands); }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task A_small_png_stays_small_and_a_wide_jpeg_becomes_a_square_webp_of_the_fixed_size()
    {
        using var small = Image.Black(20, 20) + 120;
        var png = await IconImage.MakeAsync(small.WriteToBuffer(".png"), Ct);
        Assert.Equal("image/webp", png.ContentType);
        Assert.Equal((20, 20), (Read(png.Bytes).Width, Read(png.Bytes).Height));      // never enlarged

        using var tall = Image.Black(40, 20) + 120;
        var cropped = Read((await IconImage.MakeAsync(tall.WriteToBuffer(".png"), Ct)).Bytes);
        Assert.Equal(cropped.Width, cropped.Height);                                  // square, cover

        using var wide = Image.Black(900, 300) + 90;
        var jpeg = await IconImage.MakeAsync(wide.WriteToBuffer(".jpg"), Ct);
        Assert.Equal((IconImage.Side, IconImage.Side), (Read(jpeg.Bytes).Width, Read(jpeg.Bytes).Height));
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(jpeg.Bytes, 0, 4));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><script>alert(1)</script></svg>")]
    [InlineData("  \n<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("<html><body>not a picture</body></html>")]
    [InlineData("this is plain junk text, long enough to be tried")]
    public async Task Svg_markup_and_junk_are_refused(string text)
    {
        var e = await Assert.ThrowsAsync<ImageRefusedException>(() => IconImage.MakeAsync(System.Text.Encoding.UTF8.GetBytes(text), Ct));
        Assert.Equal(ImageRefusal.Unreadable, e.Reason);
    }

    [Fact]
    public async Task More_than_one_megabyte_and_a_cut_off_picture_are_refused()
    {
        var big = await Assert.ThrowsAsync<ImageRefusedException>(() => IconImage.MakeAsync(new byte[IconImage.MaxBytes + 1], Ct));
        Assert.Equal(ImageRefusal.TooLarge, big.Reason);
        using var small = Image.Black(20, 20) + 120;
        var png = small.WriteToBuffer(".png");
        await Assert.ThrowsAsync<ImageRefusedException>(() => IconImage.MakeAsync(png.AsMemory(0, 40), Ct));
        await Assert.ThrowsAsync<ImageRefusedException>(() => IconImage.MakeAsync(Array.Empty<byte>(), Ct));
    }
}
