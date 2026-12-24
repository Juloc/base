using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>A banner's "⋮" can be left to the wide screen, where the phone's bar holds the same lines.</summary>
public class MediaHeroMenuTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_pair_of_columns_and_a_wide_timeline_are_asked_for_and_not_the_default()
    {
        Assert.Contains("panel-grid-in pair", Render(new PanelGrid(new Text("a"), new Text("b")) { Two = true }));
        Assert.DoesNotContain("pair", Render(new PanelGrid(new Text("a"), new Text("b"))));
        TimelineEntry[] one = [new("Today", "ok", "Done")];
        Assert.Contains("timeline wide", Render(new Timeline("common.back", one) { Wide = true }));
        Assert.DoesNotContain("timeline wide", Render(new Timeline("common.back", one)));
    }

    [Fact]
    public void Wide_only_marks_the_menu_and_the_default_does_not()
    {
        MediaHero Hero(bool wide) => new("Title", "Text") { Menu = [MenuItem.Link("common.back", "/x", Ic.Left)], MenuWideOnly = wide };
        Assert.Contains("media-hero-more wide-only", Render(Hero(true)));
        Assert.DoesNotContain("wide-only", Render(Hero(false)));
        Assert.Contains("menu-wide", Render(Hero(true)));          // it keeps the room of a banner with a way back
        Assert.DoesNotContain("menu-wide", Render(Hero(false)));
        Assert.Contains("menu-wide", Render(new MediaHero("Title", "Text") { MenuWideOnly = true }));          // also when there is nothing in the menu now
    }

    [Fact]
    public void A_key_of_its_own_stands_in_the_place_of_the_first_key()
    {
        MediaHero Hero(IComponent? key) => new("Title", "Text") { Primary = new LinkButton("/x", "common.back", ButtonKind.Primary), PrimaryKey = key };
        Assert.Contains("href=\"/x\"", Render(Hero(null)));
        var own = Render(Hero(new Text("own key")));
        Assert.Contains("own key", own);
        Assert.DoesNotContain("href=\"/x\"", own);
    }

    [Fact]
    public void The_window_form_alone_brings_its_own_look()
    {
        static string Sheets(MediaHero hero)
        {
            var uses = new PageUses();
            var buffer = new ArrayBufferWriter<byte>();
            var h = new Html(buffer, Real["en"], "tok", null, uses);
            hero.Write(ref h);
            return string.Join(' ', uses.Files);
        }
        Assert.Contains("c/MediaWindow.css", Sheets(new MediaHero("Title", "Text") { Shot = "/icon.svg", Tone = 2 }));
        Assert.DoesNotContain("c/MediaWindow.css", Sheets(new MediaHero("Title", "Text") { Image = "/icon.svg" }));
    }
}
