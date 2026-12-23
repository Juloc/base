using Base.Ui;

namespace Base.Tests;

/// <summary>The document view (DocView): pure logic of the part. A picture is a path of THIS server (the check of Gallery), an outline page is one of the pages, the markup has its anchors and no style attribute. No database.</summary>
public class DocViewTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts(
        ("docview.of", "Page {n} of {m}"), ("docview.percent", "{n}%"), ("docview.fit", "Fit width"), ("docview.zoomin", "Zoom in"), ("docview.zoomout", "Zoom out"), ("docview.prev", "Previous page"),
        ("docview.next", "Next page"), ("docview.full", "Full screen"), ("docview.download", "Download"), ("docview.outline", "Outline"), ("docview.pages", "Pages"), ("common.close", "Close"));

    private static readonly DocPage[] Pages = [new("/p/1.png", 360, 900), new("/p/2.png", 360, 700), new("/p/3.png", 360, 700)];

    private static string Render(DocView v) => HtmlWriterTests.Render((ref Html h) => v.Write(ref h), Texts);

    public static TheoryData<string> Foreign => new()
    {
        "https://example.com/a.png", "//example.com/a.png", "/\\example.com/a.png", "javascript:alert(1)", "data:image/png;base64,AAAA", "a.png", "", "/a/../b.png", "/%2e%2e/b.png", "/a:b.png",
    };

    [Theory, MemberData(nameof(Foreign))]
    public void A_source_or_address_that_is_not_a_path_of_this_server_is_refused(string path)
    {
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", [new DocPage(path, 10, 10)]));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages) { DownloadHref = path });
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages) { FullHref = path });
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages) { CloseHref = path });
    }

    [Fact]
    public void An_outline_page_out_of_range_or_a_bad_level_or_title_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages, new DocOutline("A", 0)));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages, new DocOutline("A", 4)));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages, new DocOutline("A", 1, 3)));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages, new DocOutline(" ", 1)));
        _ = new DocView("d", "Title", Pages, new DocOutline("A", 1), new DocOutline("B", 3, 2));
    }

    [Fact]
    public void The_id_the_pages_and_the_title_are_checked()
    {
        Assert.Throws<ArgumentException>(() => new DocView("Bad Id", "Title", Pages));
        Assert.Throws<ArgumentException>(() => new DocView("d", " ", Pages));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", []));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", [new DocPage("/p/1.png", 0, 10)]));
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", [.. Enumerable.Range(0, DocView.MaxPages + 1).Select(_ => new DocPage("/p/1.png", 10, 10))]));
    }

    [Fact]
    public void The_inline_form_has_page_anchors_the_script_only_buttons_and_no_style_attribute()
    {
        var html = Render(new DocView("doc", "A <b>title</b>", Pages) { FullHref = "/doc/full" });
        foreach (var n in new[] { 1, 2, 3 }) Assert.Contains($"id=\"doc-p{n}\"", html);
        Assert.Contains("Page 1 of 3", html);
        Assert.Contains("href=\"/doc/full\"", html);
        Assert.Contains("data-act=\"in\"", html);
        Assert.Contains("dv-js", html);                      // the zoom and previous/next are left out by the stylesheet where no script runs
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("<b>title", html);             // the title is plain text
        Assert.DoesNotContain("dv-full", html);
    }

    [Fact]
    public void The_full_form_has_outline_and_thumbnail_anchors_a_close_link_and_the_sheet()
    {
        var html = Render(new DocView("doc", "Title", Pages, new DocOutline("One", 1), new DocOutline("Sub", 2, 2), new DocOutline("Three", 3)) { Full = true, CloseHref = "/back", DownloadHref = "/doc/file" });
        Assert.Contains("dv-full", html);
        Assert.Contains("href=\"/back\"", html);
        Assert.Contains("href=\"/doc/file\"", html);
        Assert.Contains("href=\"#doc-p2\"", html);
        Assert.Contains("id=\"doc-outline\"", html);         // the phone's outline is a sheet by its address
        Assert.Contains("href=\"#doc-outline\"", html);
        Assert.Contains("dv-o sub", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void The_full_form_needs_a_close_address_and_the_current_page_must_exist()
    {
        Assert.Throws<InvalidOperationException>(() => Render(new DocView("doc", "Title", Pages) { Full = true }));
        Assert.Throws<ArgumentException>(() => Render(new DocView("doc", "Title", Pages) { Current = 4 }));
    }

    [Fact]
    public void The_current_outline_line_is_the_last_one_on_or_before_the_page()
    {
        var v = new DocView("d", "T", Pages, new DocOutline("A", 1), new DocOutline("B", 1, 2), new DocOutline("C", 3));
        Assert.Equal(1, v.CurrentOutline(1));
        Assert.Equal(1, v.CurrentOutline(2));
        Assert.Equal(2, v.CurrentOutline(3));
        Assert.Equal(-1, new DocView("d", "T", Pages).CurrentOutline(1));
    }

    [Theory]
    [InlineData(0, 0, 0, 1, 1)]
    [InlineData(4, 0, 0, 1, 1)]
    [InlineData(1, -0.1f, 0, 0.5f, 0.5f)]
    [InlineData(1, 0, 0, 0, 0.5f)]
    [InlineData(1, 0.6f, 0, 0.5f, 0.5f)]
    [InlineData(1, 0, 0.9f, 0.5f, 0.2f)]
    [InlineData(1, float.NaN, 0, 0.5f, 0.5f)]
    [InlineData(1, 0, 0, float.PositiveInfinity, 0.5f)]
    public void A_mark_out_of_range_is_refused(int page, float x, float y, float w, float h) => Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages) { Marks = [new DocMark(page, x, y, w, h)] });

    [Fact]
    public void Marks_are_drawn_on_their_page_and_a_document_without_them_is_as_before()
    {
        Assert.Throws<ArgumentException>(() => new DocView("d", "Title", Pages) { Marks = [new DocMark(1, 0, 0, 0.5f, 0.5f, "Bad Key")] });
        var plain = Render(new DocView("d", "Title", Pages));
        Assert.DoesNotContain("dv-sheet\"", plain);
        Assert.DoesNotContain("dv-beside", plain);
        var html = Render(new DocView("d", "Title", Pages) { Marks = [new DocMark(2, 0.5f, 0.25f, 0.5f, 0.1f, "amount")], Beside = true });
        Assert.Equal(1, html.Split("class=\"dv-sheet\"").Length - 1);
        Assert.Contains("0 0 360 700", html);
        Assert.Contains("data-mark=\"amount\"", html);
        Assert.Contains("dv-beside", html);
    }
}
