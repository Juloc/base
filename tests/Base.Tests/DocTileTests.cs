using Base.Ui;

namespace Base.Tests;

/// <summary>The tiles of documents (DocGrid, DocTile, DocFolder, DocBeside): pictures and links are paths of this server, everything a document says is written encoded. No database.</summary>
public class DocTileTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts(("doctile.pages", "{n} pages"));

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
}
