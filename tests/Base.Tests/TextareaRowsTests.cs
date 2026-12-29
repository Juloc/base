using Base.Ui;

namespace Base.Tests;

/// <summary>A text field starts as high as its <c>rows</c> say (decision 1131): <c>field-sizing: content</c> leaves the attribute without effect, so the stylesheet of the field makes it the least height.</summary>
public class TextareaRowsTests
{
    [Fact]
    public void The_rows_of_a_text_field_are_its_least_height()
    {
        var files = KitCss.Files(KitCss.Sources([typeof(Page).Assembly]));
        var css = System.Text.Encoding.UTF8.GetString(files["c/Field.css"]);
        foreach (var rows in new[] { 2, 4, 6, 8, 20 }) Assert.Matches($@"textarea\[rows=""{rows}""\]\)\s*\{{\s*--ta-rows:\s*{rows};", css);
        Assert.Contains(".textarea[rows]:not([rows=\"1\"])", css);
        Assert.Contains("textarea:not([class])[rows]:not([rows=\"1\"])", css);
    }
}
