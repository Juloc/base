using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The two forms of the small parts (decision 984): the HTML of A and of B, the app's default and the part's own, and what is encoded.</summary>
public class StyleFormTests
{
    private static readonly (string, string)[] Words = [("t.go", "Go <&>"), ("copy.label", "Copy"), ("copy.done", "Copied"), ("copy.failed", "Failed"), ("speak.label", "Speak"), ("speak.no_voice", "No voice"), ("sort.moved", "Moved {n}"), ("sort.up", "Up"), ("sort.down", "Down"), ("sort.shown", "Shown:"), ("sort.grip", "Move:"), ("sort.drop", "Drop at {n}"), ("gallery.big", "Big"), ("gallery.prev", "Prev"), ("gallery.next", "Next"), ("common.close", "Close"), ("wdays.1", "D1"), ("fmt.weekday.1", "D1."), ("wdays.2", "D2"), ("fmt.weekday.2", "D2."), ("wdays.3", "D3"), ("fmt.weekday.3", "D3."), ("wdays.4", "D4"), ("fmt.weekday.4", "D4."), ("wdays.5", "D5"), ("fmt.weekday.5", "D5."), ("wdays.6", "D6"), ("fmt.weekday.6", "D6."), ("wdays.7", "D7"), ("fmt.weekday.7", "D7.")];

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

    // ---- the quiet link ----

    [Fact]
    public void A_quiet_link_of_form_A_is_a_wide_white_key_and_form_B_a_row_with_the_question_above_the_way()
    {
        var a = Render(new QuietLink("/x?a=1&b=2", "t.go") { QuestionKey = "t.go" });
        Assert.StartsWith("<a class=\"btn wide lg\" href=\"/x?a=1&amp;b=2\">Go &lt;&amp;&gt;</a>", a);
        var b = Render(new QuietLink("/x", "t.go") { Form = PartForm.B, QuestionKey = "t.go" });
        Assert.StartsWith("<a class=\"way-b\" href=\"/x\"><span class=\"way-ic\">", b);
        Assert.Contains("<span class=\"way-t\"><span>Go &lt;&amp;&gt;</span><b>Go &lt;&amp;&gt;</b></span>", b);
        Assert.Contains("way-b", Render(new QuietLink("/x", "t.go"), new PartForms(QuietLink: PartForm.B)));
        Assert.DoesNotContain("way-b", Render(new QuietLink("/x", "t.go") { Form = PartForm.A }, new PartForms(QuietLink: PartForm.B)));
    }

    // ---- read aloud ----

    [Fact]
    public void A_speak_button_of_form_A_is_a_round_key_and_form_B_is_the_word_itself_encoded()
    {
        var a = Render(new SpeakButton("a <b> \"c\"", "de-DE"));
        Assert.Contains("class=\"btn icon-only speak\"", a);
        Assert.DoesNotContain("<b>", a);
        var b = Render(new SpeakButton("a <b> \"c\"", "de-DE") { Form = PartForm.B });
        Assert.StartsWith("<b-speak class=\"f-b\"><button class=\"say speak\" type=\"button\"", b);
        Assert.Contains("<b>a &lt;b&gt; &quot;c&quot;</b>", b);
        Assert.Contains("data-speak=\"a &lt;b&gt; &quot;c&quot;\"", b);
        Assert.Contains("class=\"say speak\"", Render(new SpeakButton("x", "de"), new PartForms(Speak: PartForm.B)));
        Assert.DoesNotContain("say", Render(new SpeakButton("x", "de") { Form = PartForm.A }, new PartForms(Speak: PartForm.B)).Replace("say=", ""));
    }

    // ---- text to copy ----

    [Fact]
    public void A_copy_text_of_form_B_has_its_word_under_the_text_and_the_text_is_encoded_in_both_forms()
    {
        var a = Render(new CopyText("<b> & \"x\""));
        Assert.Contains("class=\"btn icon-only copy-btn\"", a);
        Assert.DoesNotContain("f-b", a);
        var b = Render(new CopyText("<b> & \"x\"") { Form = PartForm.B });
        Assert.Contains("<b-copy class=\"copy f-b\"", b);
        Assert.Contains("class=\"btn go wide lg copy-btn\"", b);
        Assert.DoesNotContain("aria-label", b);
        foreach (var html in new[] { a, b }) Assert.Contains("&lt;b&gt; &amp; &quot;x&quot;</code>", html);
        Assert.Contains("copy f-b", Render(new CopyText("x"), new PartForms(Copy: PartForm.B)));
    }

    // ---- the sortable list ----

    [Fact]
    public void A_sortable_list_of_form_B_numbers_its_rows_and_puts_the_grip_at_the_end_and_names_are_encoded()
    {
        SortItem[] items = [new("a<", null, true, "One <&>"), new("b", null, false, "Two")];
        var a = Render(new SortableList("o", "s", "m", "t.go", items));
        var b = Render(new SortableList("o", "s", "m", "t.go", items) { Form = PartForm.B });
        Assert.StartsWith("<b-sortable data-moved=", a);
        Assert.DoesNotContain("sort-n", a);
        Assert.DoesNotContain("data-drop", a);
        Assert.StartsWith("<b-sortable class=\"f-b\" data-moved=", b);
        Assert.Contains("data-drop=\"Drop at {n}\"", b);
        Assert.Contains("class=\"sort-n\"", b);
        Assert.True(a.IndexOf("sort-grip", StringComparison.Ordinal) < a.IndexOf("class=\"rn\"", StringComparison.Ordinal));
        Assert.True(b.IndexOf("sort-grip", StringComparison.Ordinal) > b.IndexOf("role=\"switch\"", StringComparison.Ordinal));
        foreach (var html in new[] { a, b }) { Assert.Contains("One &lt;&amp;&gt;", html); Assert.Contains("value=\"a&lt;\"", html); Assert.Contains("name=\"m\" value=\"b:up\"", html); }
        Assert.Contains("class=\"f-b\"", Render(new SortableList("o", "s", "m", "t.go", items), new PartForms(Sortable: PartForm.B)));
    }

    // ---- the weekdays ----

    [Fact]
    public void Weekday_chips_of_form_B_are_marked_by_one_class()
    {
        var a = Render(new WeekdayChips("d<", "t.go", [1]));
        var b = Render(new WeekdayChips("d<", "t.go", [1]) { Form = PartForm.B });
        Assert.Contains("class=\"chips wdays\"", a);
        Assert.Contains("class=\"chips wdays f-b\"", b);
        Assert.Equal(a, b.Replace(" f-b", ""));
        foreach (var html in new[] { a, b }) { Assert.Contains("name=\"d&lt;\" value=\"1\" checked", html); Assert.Contains("aria-label=\"Go &lt;&amp;&gt;\"", html); }
        Assert.Contains("wdays f-b", Render(new WeekdayChips("d", "t.go"), new PartForms(Weekdays: PartForm.B)));
    }

    // ---- the choice chips ----

    [Fact]
    public void Check_chips_of_form_B_are_tiles_with_a_box_and_the_words_stay_encoded()
    {
        CheckChip[] items = [new("a<", "Home <&>", 3) { IconName = "home" }, new("b", "Work")];
        var a = Render(new CheckChips("l", "t.go", items, ["b"]));
        var b = Render(new CheckChips("l", "t.go", items, ["b"]) { Form = PartForm.B });
        Assert.Contains("chips wraps cchips\"", a);
        Assert.Contains("class=\"chip cat-3\"", a);
        Assert.Contains("class=\"cc-ok\"", a);
        Assert.DoesNotContain("cc-box", a);
        Assert.Contains("chips wraps cchips f-b\"", b);
        Assert.Contains("class=\"cc-box\"", b);
        foreach (var html in new[] { a, b }) { Assert.Contains("Home &lt;&amp;&gt;", html); Assert.Contains("value=\"a&lt;\"", html); Assert.Contains("value=\"b\" checked", html); }
        Assert.Contains("cc-box", Render(new CheckChips("l", "t.go", items), new PartForms(Chips: PartForm.B)));
    }

    // ---- the gallery ----

    [Fact]
    public void A_gallery_of_form_B_shows_one_large_picture_with_previews_that_are_links_and_captions_stay_encoded()
    {
        GalleryItem[] items = [new("/s/1.webp", "One <&>", "/s/1-full.webp"), new("/s/2.webp", "Two \"q\"")];
        var a = Render(new Gallery(items));
        var b = Render(new Gallery(items) { Form = PartForm.B });
        Assert.StartsWith("<b-gallery><ul class=\"gallery\">", a);
        Assert.Contains("<div class=\"gal-lb\" popover=\"auto\" role=\"dialog\"", a);
        Assert.StartsWith("<b-gallery class=\"f-b\"><figure class=\"gal-stage\" data-swipes><img class=\"gal-img\" src=\"/s/1-full.webp\" alt=\"One &lt;&amp;&gt;\"", b);
        Assert.Contains("<a href=\"/s/2.webp\"><img class=\"gal-img\" src=\"/s/2.webp\" alt=\"Two &quot;q&quot;\"", b);
        Assert.DoesNotContain("gal-lb", b);
        foreach (var html in new[] { a, b }) Assert.Contains("One &lt;&amp;&gt;", html);
        Assert.Contains("f-b", Render(new Gallery(items), new PartForms(Gallery: PartForm.B)));
        Assert.DoesNotContain("data-step", Render(new Gallery(items[0]) { Form = PartForm.B }));
    }
}
