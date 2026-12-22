using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>InlineChange: the shared start and end stay plain, the differing middle is marked, the text is always encoded, nothing carries a style.</summary>
public class InlineChangeTests
{
    private static string R(string? a, string? b, bool old = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts());
        new InlineChange(a, b) { ShowOld = old }.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private const string Open = "<span class=\"inline-change\">";

    [Fact]
    public void Marks_only_the_inserted_middle() =>
        Assert.Equal(Open + "Film (2020)<mark> [1080p]</mark>.mkv</span>", R("Film (2020).mkv", "Film (2020) [1080p].mkv"));

    [Fact]
    public void Marks_a_changed_middle_with_prefix_and_suffix() =>
        Assert.Equal(Open + "Film [<mark>1080</mark>p].mkv</span>", R("Film [720p].mkv", "Film [1080p].mkv"));

    [Fact]
    public void Marks_a_changed_end_and_a_changed_start()
    {
        Assert.Equal(Open + "name.<mark>mp4</mark></span>", R("name.mkv", "name.mp4"));
        Assert.Equal(Open + "<mark>new</mark> name</span>", R("old name", "new name"));
    }

    [Fact]
    public void Equal_texts_are_plain() => Assert.Equal(Open + "same</span>", R("same", "same"));

    [Fact]
    public void Empty_old_marks_everything_and_empty_new_marks_nothing()
    {
        Assert.Equal(Open + "<mark>fresh</mark></span>", R("", "fresh"));
        Assert.Equal(Open + "<mark>fresh</mark></span>", R(null, "fresh"));
        Assert.Equal(Open + "</span>", R("gone", ""));
    }

    [Fact]
    public void A_repeated_letter_never_overlaps_start_and_end() =>
        Assert.Equal(Open + "<mark>aaa</mark></span>", R("aa", "aaa"));   // a mark grows to the whole word

    [Fact]
    public void ShowOld_marks_what_was_taken_out()
    {
        Assert.Equal(Open + "Film [<mark>720</mark>p].mkv</span>", R("Film [720p].mkv", "Film [1080p].mkv", old: true));
        Assert.Equal(Open + "Film (2020).mkv</span>", R("Film (2020).mkv", "Film (2020) [1080p].mkv", old: true));
    }

    [Fact]
    public void Text_is_always_encoded()
    {
        var html = R("a < b", "a <script>&</script> b");
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("a &lt;<mark>script&gt;&amp;&lt;/script&gt;</mark> b", html);
        Assert.DoesNotContain("<b>", R("x", "<b>"));
    }

    [Fact]
    public void A_surrogate_pair_is_not_split()
    {
        var html = R("x\U0001F600y", "x\U0001F601y");
        Assert.Equal(Open + "x<mark>\U0001F601</mark>y</span>", html);
    }

    [Fact]
    public void No_style_attribute() => Assert.DoesNotContain("style=", R("a", "b"));

    [Fact]
    public void The_css_uses_tokens_only()
    {
        var css = File.ReadAllText(Path.Combine(Repo(), "src/Base.Ui/Components/InlineChange/InlineChange.css"));
        Assert.Contains(".inline-change mark", css);
        Assert.DoesNotMatch(@"#[0-9a-fA-F]{3,8}\b|rgb\(|hsl\(|oklch\(", css);
    }

    private static string Repo()
    {
        var d = AppContext.BaseDirectory;
        while (d is not null && !File.Exists(Path.Combine(d, "VERSION"))) d = Path.GetDirectoryName(d);
        return d ?? throw new InvalidOperationException("repository root not found");
    }
}
