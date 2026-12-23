using Base.Ui;

namespace Base.Tests;

/// <summary>The tiles of documents (DocGrid, DocTile, DocFolder, DocBeside): pictures and links are paths of this server, everything a document says is written encoded. No database.</summary>
public class DocTileTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts(("doctile.pages", "{n} pages"), ("docview.of", "Page {n} of {m}"), ("docview.fit", "Fit"), ("docview.percent", "{n} %"), ("docview.zoomin", "in"), ("docview.zoomout", "out"), ("docview.prev", "prev"), ("docview.next", "next"));

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), Texts);

    [Theory, MemberData(nameof(DocViewTests.Foreign), MemberType = typeof(DocViewTests))]
    public void A_picture_that_is_not_a_path_of_this_server_is_refused(string path) => Assert.Throws<ArgumentException>(() => new DocTile("/d/1", "Title") { Picture = path });

    [Theory, InlineData("https://example.com/a"), InlineData("//example.com/a"), InlineData("javascript:alert(1)"), InlineData("a")]
    public void A_link_that_leaves_the_server_is_refused(string href) => Assert.Throws<ArgumentException>(() => new DocTile(href, "Title"));

    [Fact]
    public void Title_lines_hit_and_words_are_text()
    {
        var html = Render(new DocGrid(new DocTile("/d/1", "A <b>title</b>") { Lines = ["<i>one</i>", "two"], Hit = new DocHit("see <b> and Eiche, eiche", "<b>", "EICHE", "", "not there") }));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.Contains("A &lt;b&gt;title&lt;/b&gt;", html);
        Assert.Contains("<mark>&lt;b&gt;</mark> and <mark>Eiche</mark>, <mark>eiche</mark></q>", html);
    }

    [Fact]
    public void The_page_label_stands_from_two_pages_and_no_picture_leaves_the_file_icon()
    {
        Assert.DoesNotContain("doc-n", Render(new DocTile("/d/1", "One") { Pages = 1 }));
        Assert.Contains(">3 pages</span>", Render(new DocTile("/d/1", "Three") { Pages = 3 }));
        var none = Render(new DocTile("/d/1", "None"));
        Assert.DoesNotContain("<img", none);
        Assert.Contains("<svg", none);
    }

    [Fact]
    public void More_than_two_lines_and_no_page_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new DocTile("/d/1", "T") { Lines = ["a", "b", "c"] });
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocTile("/d/1", "T") { Pages = 0 });
    }

    [Theory, InlineData("https://example.com/a"), InlineData("//example.com/a"), InlineData("javascript:alert(1)")]
    public void A_card_and_a_list_line_lead_only_to_this_server(string href)
    {
        Assert.Throws<ArgumentException>(() => new DocCard(href, "Title"));
        Assert.Throws<ArgumentException>(() => new DocRailItem(href, "Title"));
    }

    [Theory, MemberData(nameof(DocViewTests.Foreign), MemberType = typeof(DocViewTests))]
    public void A_picture_of_a_card_or_a_list_line_is_of_this_server(string path)
    {
        Assert.Throws<ArgumentException>(() => new DocCard("/d/1", "T") { Picture = path });
        Assert.Throws<ArgumentException>(() => new DocRailItem("/d/1", "T") { Picture = path });
    }

    [Fact]
    public void Title_facts_note_and_list_lines_are_text()
    {
        var html = Render(new DocCards(new DocCard("/d/1", "A <b>title</b>") { Facts = [("doctile.pages", "<i>who</i>")], Note = "<u>dark</u>" }))
            + Render(new DocRail("doctile.pages", new DocRailItem("/d/1", "<b>name</b>") { Line = "<i>sender</i>", Current = true }));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<u>", html);
        Assert.Contains("&lt;i&gt;who&lt;/i&gt;", html);
        Assert.Contains("aria-current=\"page\"", html);
    }

    [Fact]
    public void More_than_six_facts_and_three_actions_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new DocCard("/d/1", "T") { Facts = [.. Enumerable.Repeat(("a", "b"), 7)] });
        Assert.Throws<ArgumentException>(() => new DocCard("/d/1", "T") { Actions = [.. Enumerable.Repeat<IComponent>(new LinkButton("/a", "a"), 4)] });
    }

    [Fact]
    public void Without_a_list_the_document_beside_its_facts_is_written_as_before()
    {
        var html = Render(new DocBeside(new Text("f"), new Text("d")));
        Assert.StartsWith("<div class=\"doc-beside\"><div class=\"doc-beside-doc\">", html);
    }

    [Fact]
    public void A_document_marks_the_page_it_opens_at_and_fetches_it_at_once()
    {
        DocPage[] pages = [new("/p/1.png", 600, 849), new("/p/2.png", 600, 849), new("/p/3.png", 600, 849)];
        var html = Render(new DocView("d", "T", pages) { Current = 3 });
        Assert.Contains("data-at=\"3\" loading=\"eager\"", html);
        Assert.DoesNotContain("data-at", Render(new DocView("d", "T", pages)));
        Assert.Throws<ArgumentException>(() => Render(new DocView("d", "T", pages) { Current = 4 }));
    }
}
