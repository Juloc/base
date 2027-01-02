using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The row of a slim form (decision 946).</summary>
public sealed class FoldRowTests
{
    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("time.allday", "All day"), ("foldrow.add", "add"), ("foldrow.check", "check")]), null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_row_is_a_details_with_label_value_and_its_fields_and_needs_no_script()
    {
        var html = Render(new FoldRow("time.allday", new El(Tag.Input)) { Icon = Ic.Bell, Value = "10 min before" });
        Assert.Contains("<details class=\"fr\"><summary>", html);
        Assert.Contains("10 min before", html);
        Assert.Contains("<div class=\"fr-b\"><input></div></details>", html);
        Assert.DoesNotContain("b-foldrow", html);
    }

    [Fact]
    public void A_long_value_stands_whole_when_the_row_says_so()
    {
        Assert.Contains("<details class=\"fr whole\"><summary>", Render(new FoldRow("time.allday") { Value = "a-long-name@a-long-domain.example.com", Whole = true }));
        Assert.DoesNotContain("whole", Render(new FoldRow("time.allday") { Value = "short" }));
    }

    [Fact]
    public void An_empty_row_says_the_quiet_word_and_the_live_one_is_wrapped()
    {
        var html = Render(new FoldRow("time.allday") { Live = true });
        Assert.Contains("fr-v none", html);
        Assert.Matches("<b-foldrow data-none=\"[^\"]+\"><details", html);
    }

    [Fact]
    public void A_wrong_field_opens_the_row_and_the_head_says_it()
    {
        var state = FormState.Failed(new Dictionary<string, string> { ["place"] = "" }, new Dictionary<string, string> { ["place"] = "required" });
        var html = Render(new FoldRow("time.allday") { State = state, Names = ["place"] });
        Assert.Contains("<details class=\"fr invalid\" open", html);
        Assert.Contains("fr-bad", html);
        Assert.DoesNotContain("open", Render(new FoldRow("time.allday") { State = state, Names = ["other"] }));
    }

    [Fact]
    public void A_colour_mark_is_a_category_class_or_a_free_colour_without_a_style()
    {
        Assert.Contains("<i class=\"fr-dot cat-5\"></i>", Render(new FoldRow("time.allday") { Cat = 5 }));
        var free = Render(new FoldRow("time.allday") { Colour = "#3F51B5" });
        Assert.Contains("fill=\"#3f51b5\"", free);
        Assert.DoesNotContain("style=", free);
        Assert.DoesNotContain("fill=", Render(new FoldRow("time.allday") { Colour = "red;x" }));
    }

    [Fact]
    public void The_late_columns_are_a_class_of_their_own()
    {
        Assert.Contains("<div class=\"sheet-cols late\">", Render(new DialogCols([], []) { LateColumns = true }));
        Assert.Contains("<div class=\"sheet-cols\">", Render(new DialogCols([], [])));
    }

    [Fact]
    public void A_fixed_row_has_no_chevron_and_takes_an_action_at_its_end()
    {
        var html = Render(new FoldRow("time.allday") { Fixed = true, Icon = Ic.Bell, Value = "10 min before", End = [new El(Tag.Button)] });
        Assert.DoesNotContain("<details", html);
        Assert.DoesNotContain("fr-c", html);
        Assert.Contains("fr-fixed", html);
        Assert.True(html.IndexOf("<button", StringComparison.Ordinal) > html.IndexOf("10 min before", StringComparison.Ordinal));
    }
}
