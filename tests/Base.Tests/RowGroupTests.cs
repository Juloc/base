using Base.Ui;

namespace Base.Tests;

/// <summary>A group of rows whose title is data: encoded, with a count beside it; the group with a text key is written as before.</summary>
public class RowGroupTests
{
    private static string Render(IComponent c)
    {
        var texts = HtmlWriterTests.Texts(("g", "Group"), ("rowgroup.count", "Entries: {n}"));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, texts, "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_title_of_data_is_encoded_and_the_count_is_said_once_to_a_screen_reader()
    {
        var html = Render(RowGroup.Named("<b>Fish & Co</b>").Counted(3));
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&lt;b&gt;Fish &amp; Co&lt;/b&gt;", html);
        Assert.Contains("<span aria-hidden=\"true\">", html);
        Assert.Contains("<span class=\"sr-only\">, Entries: 3</span>", html);
    }

    [Fact]
    public void The_group_with_a_text_key_is_written_as_before()
    {
        Assert.Equal("<li class=\"grp\"><h3 class=\"grp-title\">Group</h3><ul class=\"grp-rows\"></ul></li>", Render(new RowGroup("g")));
    }
}
