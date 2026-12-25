using Base.Ui;

namespace Base.Tests;

/// <summary>The date picker (<c>b-date</c> over a real <c>input type=date</c>): the ISO value and the name stay in the input, the words come from the page's texts, the script is used; a date field of the page without the picker does not exist.</summary>
public class DatePickerTests
{
    private static TextSet Texts => HtmlWriterTests.Texts(("d", "Due"), ("datepicker.prev", "Previous month"), ("datepicker.next", "Next month"), ("datepicker.clear", "Clear"), ("datepicker.empty", "Choose a date"), ("datepicker.any", "any"), ("filterbar.range_from", "From"), ("filterbar.range_to", "To"), ("ph", "From"));

    private static string Render(IComponent c, out IReadOnlyList<string> uses)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var collected = new PageUses();
        var h = new Html(buffer, Texts, "form-token", null, collected);
        c.Write(ref h);
        uses = collected.Files;
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_date_field_is_the_picker_around_the_real_input_that_keeps_the_ISO_value_and_the_name()
    {
        var html = Render(new FormControl("due", "d", FormState.Empty, ControlKind.Date, 0, "2026-12-19"), out var uses);
        Assert.Contains("<b-date class=\"bd\"", html);
        Assert.Contains("<input class=\"input\" id=\"f-due\" name=\"due\" type=\"date\" value=\"2026-12-19\"", html);
        Assert.Contains("data-empty=\"Choose a date\"", html);
        Assert.Contains("data-prev=\"Previous month\"", html);
        Assert.Contains("data-next=\"Next month\"", html);
        Assert.Contains("data-clear=\"Clear\"", html);
        Assert.Contains("c/DatePicker.js", uses);
        Assert.True(html.IndexOf("<b-date", StringComparison.Ordinal) < html.IndexOf("<input", StringComparison.Ordinal) && html.IndexOf("</b-date>", StringComparison.Ordinal) > html.IndexOf("<input", StringComparison.Ordinal));
    }

    [Fact]
    public Task What_a_person_types_is_read_and_the_calendar_has_one_size() =>
        NodeRun.Test("date-text.test.mjs", TestContext.Current.CancellationToken, "DatePicker/DateText.js");

    [Fact]
    public void The_field_is_a_text_without_a_name_with_the_day_in_the_pages_way_and_a_key_for_the_calendar()
    {
        var html = Render(new FormControl("due", "d", FormState.Empty, ControlKind.Date, 0, "2026-12-19"), out _);
        var text = System.Text.RegularExpressions.Regex.Match(html, "<input class=\"input bd-text\"[^>]*>").Value;
        Assert.Contains("type=\"text\"", text);
        Assert.Contains("inputmode=\"decimal\"", text);
        Assert.Contains("value=\"19.12.2026\"", text);
        Assert.Contains("placeholder=\"Choose a date\"", text);
        Assert.DoesNotContain(" name=", text);                                      // only the native input is sent
        Assert.Contains("<button class=\"bd-key\" type=\"button\"", html);
        Assert.DoesNotContain("bd-button", html);
        Assert.Equal(12, System.Text.RegularExpressions.Regex.Match(html, "data-words=\"([^\"]*)\"").Groups[1].Value.Count(c => c == '|'));      // the 13 words of DatePicker.js, in its order
    }

    [Fact]
    public void A_range_of_a_form_has_two_texts_and_one_key_and_a_field_of_a_filter_bar_stays_one_button()
    {
        var html = Render(new DateRange("a", "b", "d", "2026-12-01", "2026-12-30"), out _);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "bd-text").Count);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "bd-key"));
        Assert.Contains("value=\"01.12.2026\"", html);
        var bar = Render(new DateRange("a", "b", "d", "2026-12-01", "2026-12-30") { LabelInside = true }, out _);
        Assert.Contains("bd-button", bar);
        Assert.DoesNotContain("bd-text", bar);
    }

    [Fact]
    public void A_hidden_label_names_the_empty_field_and_other_kinds_get_no_picker()
    {
        Assert.Contains("data-empty=\"From\"", Render(new FormControl("due", "d", FormState.Empty, ControlKind.Date).LabelHidden("ph"), out _));
        var text = Render(new FormControl("n", "d", FormState.Empty, ControlKind.Number), out var uses);
        Assert.DoesNotContain("b-date", text);
        Assert.DoesNotContain("c/DatePicker.js", uses);
    }

    [Fact]
    public void A_range_is_one_picker_around_two_real_date_inputs_with_their_ISO_names_and_the_word_any()
    {
        var html = Render(new DateRange("due_from", "due_to", "d", "2026-12-01", "2026-12-30"), out var uses);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<b-date "));
        Assert.Contains("data-range", html);
        Assert.Contains("data-empty=\"any\"", html);
        Assert.Contains("name=\"due_from\" type=\"date\" value=\"2026-12-01\"", html);
        Assert.Contains("name=\"due_to\" type=\"date\" value=\"2026-12-30\"", html);
        Assert.Contains("for=\"f-due_from\"", html);
        Assert.Contains("c/DatePicker.js", uses);
    }
}
