using Base.Web.Notifications;

namespace Base.Tests;

/// <summary>The words of a notification outside a request: the language of the stored setting, and the plain text with its names filled once.</summary>
public sealed class PersonTextsTests
{
    [Theory]
    [InlineData("\"en\"", "en")]
    [InlineData("\"system\"", "system")]      // no language of the catalogue: it reads as the default there
    [InlineData("7", null)]
    [InlineData("not json", null)]
    public void The_language_is_read_from_the_stored_setting(string stored, string? language) => Assert.Equal(language, PersonTexts.Language(stored));

    [Fact]
    public void A_text_is_plain_and_a_value_is_never_read_as_a_name()
    {
        var set = HtmlWriterTests.Texts(("done", "{name} & {other} fertig {unknown}"));
        Assert.Equal("{other} & <b> fertig {unknown}", PersonTexts.Plain(set, "done", ("name", "{other}"), ("other", "<b>")));
        Assert.Equal("{name} & {other} fertig {unknown}", PersonTexts.Plain(set, "done"));
    }
}
