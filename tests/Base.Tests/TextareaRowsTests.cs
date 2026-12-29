using Base.Ui;

namespace Base.Tests;

/// <summary>A multiline field starts as high as an app asks with <see cref="FormControl.Rows"/> (decision 1131); a field without the number carries no mark, so no stylesheet rule changes it.</summary>
public class TextareaRowsTests
{
    private static string Render(FormControl field) =>
        HtmlWriterTests.Render((ref Html h) => field.Write(ref h), HtmlWriterTests.Texts(("l", "Text")));

    private static FormControl Field(ControlKind kind = ControlKind.Multiline) => new("text", "l", FormState.Empty, kind);

    [Theory]
    [InlineData(ControlKind.Multiline, "<textarea class=\"textarea\" ", "rows=\"4\"")]
    [InlineData(ControlKind.Code, "<textarea class=\"textarea mono\" ", "rows=\"8\"")]
    public void A_field_without_the_number_carries_no_mark(ControlKind kind, string start, string rows)
    {
        var html = Render(Field(kind));
        Assert.Contains(start, html);
        Assert.Contains(rows, html);
        Assert.DoesNotContain("as-rows", html);
    }

    [Theory]
    [InlineData(6, 6)]
    [InlineData(1, 2)]
    [InlineData(40, 16)]
    public void A_field_with_the_number_is_marked_and_says_its_rows(int asked, int rows)
    {
        var html = Render(Field().Rows(asked));
        Assert.Contains("<textarea class=\"textarea as-rows\" ", html);
        Assert.Contains($"rows=\"{rows}\"", html);
    }

    [Fact]
    public void Only_a_multiline_field_has_rows() => Assert.Throws<InvalidOperationException>(() => Field(ControlKind.Text).Rows(6));

    [Fact]
    public void The_stylesheet_sizes_marked_fields_only()
    {
        var css = System.Text.Encoding.UTF8.GetString(KitCss.Files(KitCss.Sources([typeof(Page).Assembly]))["c/Field.css"]);
        for (var n = 2; n <= 16; n++) Assert.Contains($".textarea.as-rows[rows=\"{n}\"]", css);
        Assert.Equal(15, System.Text.RegularExpressions.Regex.Count(css, @"\[rows[=\]]"));      // no rule for a textarea that only says rows
    }
}
