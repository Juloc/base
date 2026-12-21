using Base.Ui;

namespace Base.Tests;

/// <summary>The small options apps wrote by hand before: a link button with words and an id, a check box outside its form, the number of a widget.</summary>
public class SmallOptionTests
{
    private static string R(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("t.words", "To {n}"), ("t.next", "Next")]));

    [Fact]
    public void A_link_button_fills_the_places_of_its_text_escaped_and_carries_its_id()
    {
        var html = R(new LinkButton("/x", "t.words", ButtonKind.Primary) { Words = [("n", "<5>")], Id = "go" });
        Assert.Contains("id=\"go\"", html); Assert.Contains("&lt;5&gt;", html); Assert.DoesNotContain("<5>", html);
        Assert.DoesNotContain(" id=", R(new LinkButton("/x", "t.next", ButtonKind.Quiet)));
    }

    [Fact]
    public void A_check_box_outside_its_form_names_it()
    {
        Assert.Contains("form=\"apply-form\"", R(new FormCheck("drift", "t.next", FormState.Empty) { FormId = "apply-form" }));
        Assert.DoesNotContain("form=", R(new FormCheck("drift", "t.next", FormState.Empty)));
    }

    [Fact]
    public void The_number_of_a_widget_stands_over_its_words() =>
        Assert.Matches("<div class=\"d-big\"><b>1[,.]?234</b><span>[^<]+</span></div>", R(new WidgetNumber(1234, "t.next")));

    [Fact]
    public void Quiet_words_stay_in_the_line_and_are_encoded() =>
        Assert.Equal("<span class=\"muted\">&lt;b&gt;</span><p class=\"muted\">x</p>", R(new Muted(new Text("<b>")) { Inline = true }) + R(new Muted(new Text("x"))));
}
