using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>A region that follows the live stream: the state at load is the page, the element carries only checked addresses, and a page's feed and regions share one connection (stream.js).</summary>
public class LiveRegionTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_region_is_the_state_at_load_inside_an_element_that_names_its_part_and_stream()
    {
        var uses = new PageUses();
        var html = Render(new LiveRegion("tiles", "/parts/tiles?x=1&y=2", "/api/live/overview", new Text("now <b>")), uses);
        Assert.Equal("<b-region class=\"live-region\" data-region=\"tiles\" data-src=\"/parts/tiles?x=1&amp;y=2\" data-stream=\"/api/live/overview\">now &lt;b&gt;</b-region>", html);
        Assert.Equal(["c/LiveRegion.css", "c/LiveRegion.js"], uses.Files);
        // without a stream it follows nothing: no script, no data
        var plain = new PageUses();
        Assert.Equal("<b-region class=\"live-region\">now</b-region>", Render(new LiveRegion("tiles", "/parts/tiles", null, new Text("now")), plain));
        Assert.Empty(plain.Files);
        // an address that is not of this server's kind, and a name that is not one, are mistakes of the code
        Assert.Throws<ArgumentException>(() => Render(new LiveRegion("tiles", "javascript:alert(1)", "/api/live/x")));
        Assert.Throws<ArgumentException>(() => Render(new LiveRegion("Tiles <1>", "/parts/tiles", "/api/live/x")));
    }

    [Fact]
    public void The_page_keeps_one_connection_per_stream_for_its_feed_and_its_regions()
    {
        var assets = new Assets(typeof(Page).Assembly);
        Assert.True(assets.Has("c/stream.js"));
        Assert.True(assets.Has("c/LiveRegion.js") && assets.Has("c/LiveRegion.css"));
        foreach (var file in new[] { "LiveFeed", "LiveRegion" })
        {
            var js = new StreamReader(typeof(Page).Assembly.GetManifestResourceStream($"assets/c/{file}.js")!).ReadToEnd();
            Assert.Contains("from './stream.js'", js);
            Assert.DoesNotContain("new EventSource", js);          // only stream.js opens a connection
        }
    }

    [Fact]
    public void A_region_is_told_by_name_through_the_hub()
    {
        var hub = new LiveHub();
        using var sub = hub.Subscribe("t");
        hub.PublishRegion("t", "tiles");
        Assert.True(sub.Reader.TryRead(out var e));
        Assert.Equal(new LiveEvent("region", "tiles"), e);
        Assert.Throws<ArgumentException>(() => hub.PublishRegion("t", "Not A Name"));
    }
}
