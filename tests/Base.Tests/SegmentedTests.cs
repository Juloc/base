using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The segmented choice marks the chosen option up to seven (the thumb is moved by CSS rules, one per place) and refuses more.</summary>
public class SegmentedTests
{
    private static string Render(int count, int chosen)
    {
        var texts = HtmlWriterTests.Texts(("l", "Day"));
        var choices = Enumerable.Range(1, count).Select(i => new Choice(i.ToString(), "", Text: "d" + i)).ToArray();
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, texts, "form-token");
        new FormSegmented("day", "l", FormState.Empty, choices, chosen.ToString()).Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void Six_and_seven_options_are_marked_on_every_place(int count)
    {
        var css = Repo.Read("src", "Base.Ui", "Kit", "kit.css");
        Assert.Contains($".mini:has(> label:nth-of-type({count})) .thumb {{ width: calc((100% - 6px) / {count}); }}", css);
        for (var chosen = 1; chosen <= count; chosen++)
        {
            var radios = Regex.Matches(Render(count, chosen), "<input[^>]*type=\"radio\"[^>]*>").Select(m => m.Value).ToList();
            Assert.Equal(chosen - 1, radios.FindIndex(r => r.Contains(" checked")));
            if (chosen > 1) Assert.Contains($".mini:has(> label:nth-of-type({chosen}) input:checked) .thumb {{ transform: translateX({(chosen - 1) * 100}%); }}", css);
        }
    }

    [Fact]
    public void Eight_options_are_refused_when_the_page_is_written()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Render(8, 1));
        Assert.Contains("at most 7", error.Message);
    }
}
