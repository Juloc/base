using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The two forms of the small parts (decision 984): the HTML of A and of B, the app's default and the part's own, and what is encoded.</summary>
public class StyleFormTests
{
    private static readonly (string, string)[] Words = [("t.go", "Go <&>")];

    private static string Render(IComponent c, PartForms? app = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "test-token", null, null) { Forms = app ?? PartForms.Default };
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // ---- the post button ----

    [Fact]
    public void A_post_button_of_form_A_is_the_usual_key_and_form_B_is_tinted_by_what_happens()
    {
        var a = Render(new PostButton("/x", "t.go"));
        Assert.Contains("class=\"btn\"", a);
        Assert.DoesNotContain("f-b", a);
        Assert.Contains("Go &lt;&amp;&gt;", a);

        Assert.Contains("class=\"btn f-b tone-accent\"", Render(new PostButton("/x", "t.go") { Form = PartForm.B }));
        Assert.Contains("class=\"btn f-b tone-ok\"", Render(new PostButton("/x", "t.go") { Form = PartForm.B, Tint = ButtonTint.Ok }));
        Assert.Contains("class=\"btn ghost dgo f-b tone-bad\"", Render(new PostButton("/x", "t.go") { Form = PartForm.B, Kind = ButtonKind.QuietDanger }));
        Assert.DoesNotContain("f-b", Render(new PostButton("/x", "t.go") { Form = PartForm.B, Kind = ButtonKind.Primary }));
        Assert.Contains("f-b tone-accent", Render(new PostButton("/x", "t.go") { Form = PartForm.B, ConfirmHref = "/y" }));
    }

    [Fact]
    public void The_app_says_the_form_of_every_post_button_once_and_a_place_may_say_the_other()
    {
        var app = new PartForms(PostButton: PartForm.B);
        Assert.Contains("f-b", Render(new PostButton("/x", "t.go"), app));
        Assert.DoesNotContain("f-b", Render(new PostButton("/x", "t.go") { Form = PartForm.A }, app));
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "test-token", null, null) { Forms = app };
        PostButton.Write(ref h, "/x", "t.go");
        Assert.Contains("f-b tone-accent", Encoding.UTF8.GetString(buffer.WrittenSpan));
    }
}
