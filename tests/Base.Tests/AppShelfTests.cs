using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The store's parts (decision 942): AppShelf, AppGallery, the window of MediaHero and the view switch of the filter bar.</summary>
public class AppShelfTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shelf_writes_one_link_and_one_action_per_app_and_escapes_the_words(bool large)
    {
        ShelfApp App(string name, string page) => new(name, page) { Line = "a <i>line</i>", Action = new LinkButton(page + "/open", "common.back") };
        var html = Render(new AppShelf("Apps", [App("<b>one</b>", "/a"), App("two", "/b")]) { Large = large });

        Assert.Equal(2, Count(html, "class=\"as-name\""));
        Assert.Equal(1, Count(html, "href=\"/a\""));
        Assert.Equal(1, Count(html, "href=\"/b\""));
        Assert.Equal(2, Count(html, "class=\"as-do\""));
        Assert.Equal(1, Count(html, "href=\"/a/open\""));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.Contains("&lt;b&gt;one&lt;/b&gt;", html);
    }

    [Theory]
    [InlineData("https://example.com/a.png")]
    [InlineData("//example.com/a.png")]
    [InlineData("/a/../b.png")]
    public void A_picture_that_is_no_path_of_this_server_is_refused(string path)
    {
        Assert.Throws<ArgumentException>(() => new ShelfApp("a", "/a") { ImageHref = path });
        Assert.Throws<ArgumentException>(() => new ShelfApp("a", "/a") { Preview = path });
        Assert.Throws<ArgumentException>(() => Render(new AppGallery([(path, "c")])));
        Assert.Throws<ArgumentException>(() => Render(new MediaHero("t", "") { Shot = path, Tone = 1 }));
    }

    [Fact]
    public void A_window_needs_a_tone_and_stands_without_a_background_picture()
    {
        var html = Render(new MediaHero("t", "") { Shot = "/icon.svg", Tone = 7 });
        Assert.Contains("has-image has-shot tone-7", html);
        Assert.Equal(1, Count(html, "src=\"/icon.svg\""));

        Assert.Throws<ArgumentException>(() => Render(new MediaHero("t", "") { Shot = "/icon.svg", Tone = 1, Image = "/icon.svg" }));
        Assert.Throws<ArgumentException>(() => Render(new MediaHero("t", "") { Shot = "/icon.svg" }));
        Assert.Throws<ArgumentException>(() => Render(new MediaHero("t", "") { Tone = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaHero("t", "") { Shot = "/icon.svg", Tone = 8 }));
    }

    [Fact]
    public void The_view_switch_keeps_the_search_and_the_filters_in_its_links()
    {
        var bar = new FilterBar("viewswitch.label", "/store", [FilterItem.Multi("cat", "viewswitch.label", [new Choice("home", "") { Text = "Home" }], ["home"])])
        {
            SearchValue = "a b",
            Views = new ViewSwitch("view", "small", new("large", "viewswitch.label", Ic.Grid), new("small", "viewswitch.label", Ic.List)),
        };
        var html = Render(bar);
        Assert.Contains("href=\"/store?view=large&amp;q=a%20b&amp;cat=home\"", html);
        Assert.Contains("href=\"/store?view=small&amp;q=a%20b&amp;cat=home\"", html);
    }

    [Fact]
    public void The_window_never_lies_behind_the_words_and_the_way_back_can_be_for_wide_screens_only()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "Media", "Media.css");
        Assert.Contains(".card.media-hero.has-shot.has-shot::before { content: none; }", css);          // nothing dims the picture: it stands under or beside the words
        Assert.Contains("@media (max-width: 899px) { .media-hero-back.wide-only { display: none; } }", css);
    }

    [Fact]
    public void One_column_and_row_menus_are_asked_for_and_not_the_default()
    {
        ShelfApp Row() => new("one", "/a") { More = new Menu("shell.head_more", MenuItem.Link("common.back", "/x", Ic.Left)) };
        var plain = Render(new AppShelf("Sources", [Row()]));
        Assert.DoesNotContain("as-one", plain);
        Assert.DoesNotContain("as-more", plain);
        var list = Render(new AppShelf("Sources", [Row()]) { OneColumn = true, Menus = true });
        Assert.Contains("as-shelf as-one as-menus", list);
        Assert.Contains("as-more", list);
        Assert.DoesNotContain("as-do", list);          // no key and no place held for one
        Assert.Contains("class=\"as-count\">1<", list);
    }
}
