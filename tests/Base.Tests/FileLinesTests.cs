using System.Collections.Frozen;
using Base.Ui;

namespace Base.Tests;

/// <summary>The lines of files (decision 891): names are data, each kind of end writes its input or link, the list is in the rows look.</summary>
public class FileLinesTests
{
    private static string Render(IComponent c) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), new TextSet("en", new Dictionary<string, byte[]> { ["x.field"] = "Name"u8.ToArray() }.ToFrozenDictionary()));

    [Fact]
    public void A_name_with_markup_stays_text_and_addresses_are_encoded()
    {
        var html = Render(new FileLines(new FileLine(LinePicture.File("<b>x\"y.<i>"), new Text("<b>x\"y</b>"), LineEnd.Check("p", "/a\"><i>")),
            new FileLine(LinePicture.File("a.png", "/thumb?path=\"<i>"), new Text("a.png"), LineEnd.Link("/pick?path=\"<i>"))));
        Assert.DoesNotContain("<b>x", html);
        Assert.DoesNotContain("<i>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;b&gt;x&quot;y&lt;/b&gt;", html);
    }

    [Fact]
    public void Each_end_writes_its_own_input_or_link_in_a_list_of_rows()
    {
        var html = Render(new FileLines(
            new FileLine(LinePicture.Folder, new Text("Photos"), LineEnd.Link("/pick?path=a")),
            new FileLine(LinePicture.File("report.pdf"), new Text("report.pdf"), LineEnd.Check("p", "/report.pdf", true)) { Size = 2048, At = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero) },
            new FileLine(LinePicture.Of(Ic.Folder), new Text("Here"), LineEnd.Radio("dest", "here")),
            new FileLine(LinePicture.Of(Ic.Plus), new Text("New folder"), LineEnd.Radio("dest", "new", false, new LineField("newdir", "x.field", "x"))),
            new FileLine(LinePicture.File("noending"), new Text("noending"))));
        Assert.Contains("class=\"list v-rows file-lines\"", html);
        Assert.Contains("<a class=\"row wrap\" href=\"/pick?path=a\">", html);
        Assert.Contains("class=\"t-check\" type=\"checkbox\" name=\"p\" value=\"/report.pdf\" checked", html);
        Assert.Contains("class=\"ft-pic file cat-8\"><b>PDF</b>", html);
        Assert.Contains("type=\"radio\" name=\"dest\" value=\"here\">", html);
        Assert.Contains("<label class=\"row wrap\" for=\"fline-1\">", html);
        Assert.Contains("name=\"newdir\"", html);
        Assert.Contains("value=\"new\" id=\"fline-1\" aria-labelledby=\"fline-1-n\"", html);
        Assert.Contains("<div class=\"row wrap\"><span class=\"ft-pic file cat-4\">", html);
    }
}
