using Base.Ui;

namespace Base.Tests;

/// <summary>The frame of a page inside another app's dialog (decision 891): body and foot are written, the data attributes and the address are encoded.</summary>
public class EmbeddedPageTests
{
    private static string Render(IComponent c) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), new TextSet("en", System.Collections.Frozen.FrozenDictionary<string, byte[]>.Empty));

    [Fact]
    public void Body_and_foot_are_written_and_the_attributes_are_encoded()
    {
        var html = Render(new EmbeddedPage([new Text("the body")], new Text("the foot")) { Data = new Dictionary<string, string> { ["result"] = "{\"a\":\"<b>\"}" } });
        Assert.Contains("<div class=\"embed-page\" data-result=\"{&quot;a&quot;:&quot;&lt;b&gt;&quot;}\">", html);
        Assert.Contains("<div class=\"embed-col\"><div class=\"embed-body\">the body</div><div class=\"embed-foot\">the foot</div></div></div>", html);
        Assert.DoesNotContain("<form", html);
    }

    [Fact]
    public void With_an_address_body_and_foot_are_one_form()
    {
        var html = Render(new EmbeddedPage([new Text("x")], new Text("y")) { Post = "/save?a=\"<" });
        Assert.Contains("<form class=\"embed-col\" method=\"post\" action=\"/save?a=&quot;&lt;\"", html);
        Assert.EndsWith("<div class=\"embed-foot\">y</div></form></div>", html);
    }

    [Fact]
    public void A_name_that_is_no_attribute_name_is_refused() =>
        Assert.Throws<ArgumentException>(() => Render(new EmbeddedPage([]) { Data = new Dictionary<string, string> { ["x\" onclick"] = "1" } }));
}
