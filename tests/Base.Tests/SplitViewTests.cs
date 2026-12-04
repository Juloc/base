using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The list beside an entry (SHELL-05): real links, the entry shown marked, the detail next to them; what the browser lays out is walked by the behaviours "PC layout" of the walkthrough.</summary>
public class SplitViewTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("items.title", "Items"), ("items.none", "Nothing yet"), ("d", "Detail"));

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Words, "tok");
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_list_is_a_nav_of_links_the_entry_shown_is_marked_and_the_detail_stands_beside_it()
    {
        var html = Render(new SplitView("items.title", [new SplitItem("/items/1", "A <b> & c", "second line", Current: false), new SplitItem("/items/2", "Two", Current: true)], new Card("d")));
        Assert.StartsWith("<div class=\"split\"><nav class=\"split-list\" aria-label=\"Items\">", html);
        Assert.Contains("<a class=\"split-item\" href=\"/items/1\">", html);
        Assert.Contains("<a class=\"split-item\" href=\"/items/2\" aria-current=\"true\">", html);
        Assert.Equal(1, html.Split("aria-current=\"true\"").Length - 1);                    // exactly one entry is marked
        Assert.Contains("A &lt;b&gt; &amp; c", html);                                       // a title is data: encoded
        Assert.Contains("<span class=\"split-sub\">second line</span>", html);
        Assert.True(html.IndexOf("class=\"split-list\"", StringComparison.Ordinal) < html.IndexOf("class=\"split-detail stack\"", StringComparison.Ordinal));
        Assert.Contains("class=\"split-detail stack\"><section class=\"card", html);
        // an empty list says so when it is told how
        Assert.Contains("<p class=\"split-empty\">Nothing yet</p>", Render(new SplitView("items.title", [], new Card("d")) { EmptyKey = "items.none" }));
    }
}
