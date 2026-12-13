using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The small options that apps built themselves first (decisions 590 to 596): what is written, what is escaped, what needs no script.</summary>
public class OptionsPartsTests
{
    private static readonly (string, string)[] Words =
    [
        ("t.title", "Title <&>"), ("t.a", "Alpha <&>"), ("t.b", "Beta"), ("t.name", "Name {name}"), ("common.cancel", "Cancel"), ("common.delete", "Delete"),
    ];

    private static string R(IComponent c, string? token = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), token);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_card_can_carry_an_id_for_a_link_inside_the_page_and_the_value_is_escaped()
    {
        var html = R(new Card("t.title", new T("t.b")) { Id = "new-link" });
        Assert.StartsWith("<section id=\"new-link\" class=\"card pad stack\">", html);
        Assert.DoesNotContain(" id=", R(new Card("t.title")));
        var bad = R(new Card("t.title") { Id = "a\"><script>x" });
        Assert.DoesNotContain("<script>", bad);
        Assert.Contains("id=\"a&quot;&gt;&lt;script&gt;x\"", bad);
    }

    [Fact]
    public void A_link_button_can_be_mini_like_a_post_button_and_is_full_size_otherwise()
    {
        Assert.Contains("<a class=\"btn ghost icon-only sm\" href=\"/x\"", R(new LinkButton("/x", "t.b", ButtonKind.Quiet) { IconOnly = true, Mini = true }));
        Assert.DoesNotContain(" sm", R(new LinkButton("/x", "t.b", ButtonKind.Quiet)));
        Assert.Contains("class=\"btn ghost sm\"", R(new PostButton("/x", "t.b"), "tok"));
    }
}
