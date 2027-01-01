using Base.Ui;

namespace Base.Tests;

/// <summary>Which text of a mail a row offers to copy (SplitRow.Copy): short and plain, else nothing at all.</summary>
public class SplitCopyTests
{
    [Theory]
    [InlineData("482 913", true)]
    [InlineData("AB-12-cd", true)]
    [InlineData("123456789012", true)]
    [InlineData("1234567890123", false)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("<b>1</b>", false)]
    [InlineData("12\n34", false)]
    [InlineData("pässe", false)]
    [InlineData("a/b", false)]
    public void Only_a_short_plain_code_is_offered(string? text, bool shown) => Assert.Equal(shown ? text : null, SplitRow.Copyable(text));
}
