using System.Text.RegularExpressions;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>Five stars in one row: the read-only form and the form field 0 to 5.</summary>
public class StarsTests
{
    private static TextSet Texts => HtmlWriterTests.Texts(("stars.of_five", "{n} of 5 stars"), ("stars.none", "No rating"), ("r", "Rating"), ("form.error.required", "Please fill this in"), ("form.error.invalid", "Not valid"));

    private static string Render(IComponent c)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts, "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string[] Radios(string html) => [.. Regex.Matches(html, "<input[^>]*type=\"radio\"[^>]*>").Select(m => m.Value)];

    private static string Value(string radio) => Regex.Match(radio, "value=\"(\\d)\"").Groups[1].Value;

    private static string Checked(string html) => Value(Assert.Single(Radios(html), r => r.Contains(" checked")));

    [Fact]
    public void Read_only_says_the_words_once_and_zero_writes_nothing()
    {
        Assert.Equal("", Render(new Stars(0)));
        var html = Render(new Stars(4));
        Assert.Single(Regex.Matches(html, "4 of 5 stars"));
        Assert.Equal(4, Regex.Matches(html, "class=\"star on\"").Count);
        Assert.Equal(5, Regex.Matches(html, "class=\"star[^\"]*\" aria-hidden=\"true\"").Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Stars(6));
    }

    [Fact]
    public void The_field_posts_0_to_5_and_shows_the_chosen_value()
    {
        var html = Render(new FormStars("stars", "r", FormState.Empty, start: 2));
        Assert.Equal(["1", "2", "3", "4", "5", "0"], Radios(html).Select(Value));
        Assert.All(Radios(html), r => Assert.Contains("name=\"stars\"", r));
        Assert.Equal("2", Checked(html));
        Assert.Equal("0", Checked(Render(new FormStars("stars", "r", FormState.Empty))));
        Assert.Equal(4, FormStars.Parse("4"));
        Assert.Equal(0, FormStars.Parse("9"));
        Assert.Equal(0, FormStars.Parse(null));
    }

    [Fact]
    public void The_field_shows_what_was_posted_and_its_error()
    {
        var state = new FormState(new FormData(new FormCollection(new Dictionary<string, StringValues> { ["stars"] = "5" })), new Dictionary<string, string> { ["stars"] = "required" });
        var html = Render(new FormStars("stars", "r", state, start: 1));
        Assert.Equal("5", Checked(html));
        Assert.Contains("class=\"field invalid\"", html);
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Contains("id=\"f-stars-error\"", html);
        Assert.Contains("Please fill this in", html);
    }
}
