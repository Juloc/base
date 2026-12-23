using Base.Ui;

namespace Base.Tests;

/// <summary>The folders of documents: pictures and links are paths of this server, the name and lines are written encoded. No database.</summary>
public class DocFolderTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts());

    [Theory, MemberData(nameof(DocViewTests.Foreign), MemberType = typeof(DocViewTests))]
    public void A_picture_that_is_not_a_path_of_this_server_is_refused(string path) => Assert.Throws<ArgumentException>(() => new DocFolder("/f/1", "Name") { Pictures = ["/p/1.png", path] });

    [Fact]
    public void A_folder_takes_two_pictures_two_lines_and_a_local_link()
    {
        Assert.Throws<ArgumentException>(() => new DocFolder("/f/1", "N") { Pictures = ["/a.png", "/b.png", "/c.png"] });
        Assert.Throws<ArgumentException>(() => new DocFolder("/f/1", "N") { Lines = ["a", "b", "c"] });
        Assert.Throws<ArgumentException>(() => new DocFolder("https://example.com/", "N"));
    }

    [Fact]
    public void Name_and_lines_are_text()
    {
        var html = Render(new DocFolders(new DocFolder("/f/1", "A <b>name</b>") { Lines = ["<i>x</i>"] }));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<img", html);
    }
}
