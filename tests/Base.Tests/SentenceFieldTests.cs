using System.Collections.Frozen;
using Base.Core;
using Base.Ui;

namespace Base.Tests;

/// <summary>The sentence field's markup (decision 932): one form, the add key first (Enter adds), "Change" posting the same text elsewhere, and a plate that carries the places of the understood words.</summary>
public class SentenceFieldTests
{
    // every text is its key
    private static readonly TextSet Keys = new("en", new[] { "x.label", "sentencefield.add", "sentencefield.change", "sentencefield.placeholder" }
        .ToFrozenDictionary(k => k, System.Text.Encoding.UTF8.GetBytes));

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), Keys);

    [Fact]
    public void Enter_adds_and_change_posts_the_same_form_to_the_dialog()
    {
        var html = Render(new SentenceField("text", "x.label", "/add") { ReadPath = "/read", ChangePath = "/change", Autofocus = true });
        Assert.Contains("<b-sentence class=\"sentence\" data-read=\"/read\">", html);
        Assert.Contains("action=\"/add\"", html);
        Assert.Contains("autofocus", html);
        Assert.Contains("formaction=\"/change\" data-dialog", html);
        Assert.True(html.IndexOf("sentencefield.add", StringComparison.Ordinal) < html.IndexOf("formaction=\"/change\"", StringComparison.Ordinal));          // the first submit key is the one Enter presses
        Assert.Contains("<div class=\"sf-said\"></div>", html);
    }

    [Fact]
    public void Without_reading_and_change_there_is_no_plate() => Assert.DoesNotContain("sf-plate", Render(new SentenceField("text", "x.label", "/add")));

    [Fact]
    public void The_plate_shows_what_was_read_encoded_with_the_places_of_the_words()
    {
        var read = SentenceReader.Read("<b> morgen 14-15 Uhr", new DateOnly(2027, 1, 15));
        var html = Render(new SentencePlate(read) { Lead = "BHF", Note = "next lesson", Badges = [new PlateBadge("<i>")] });
        Assert.Contains("data-spans=\"4:6,11:9\"", html);
        Assert.Contains("<strong>&lt;b&gt;</strong>", html);
        Assert.Contains("BHF · ", html);
        Assert.Contains("14:00–15:00 · next lesson", html.Replace("&#8211;", "–").Replace("&#183;", "·").Replace("&#xB7;", "·"));
        Assert.Contains("&lt;i&gt;", html);
    }

    [Theory]
    [InlineData("//example.com/x")]
    [InlineData("https://example.com/x")]
    public void Only_paths_of_this_server(string path) => Assert.Throws<ArgumentException>(() => Render(new SentenceField("text", "x.label", "/add") { ReadPath = path }));
}
