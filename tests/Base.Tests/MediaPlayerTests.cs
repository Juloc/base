using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The browser's own video and sound players (<c>MediaPlayer</c>, decision 871). No database.</summary>
public class MediaPlayerTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private static string Render(IComponent c, PageUses uses)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], uses: uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_players_write_controls_preload_and_playsinline_and_encode_the_address()
    {
        var uses = new PageUses();
        var video = Render(MediaPlayer.Video("/files/a?x=1&y=\"2\"", "Clip <b>1</b>"), uses);
        Assert.StartsWith("<video class=\"media-video\" controls preload=\"metadata\" playsinline src=\"/files/a?x=1&amp;y=&quot;2&quot;\"", video);
        Assert.Contains("aria-label=\"Clip &lt;b&gt;1&lt;/b&gt;\"", video);
        Assert.Contains("<a href=\"/files/a?x=1&amp;y=&quot;2&quot;\" download>Download</a></video>", video);
        Assert.Contains("c/MediaPlayer.css", uses.Files);

        var audio = Render(MediaPlayer.Audio("/files/b.mp3", "Song"), new PageUses());
        Assert.StartsWith("<audio class=\"media-audio\" controls preload=\"metadata\" src=\"/files/b.mp3\"", audio);
        Assert.DoesNotContain("playsinline", audio);
        Assert.DoesNotMatch(@"\sstyle=|\son[a-z]+=", video + audio);

        Assert.Throws<ArgumentException>(() => MediaPlayer.Video("javascript:alert(1)", "x"));
        Assert.Throws<ArgumentException>(() => MediaPlayer.Audio("", "x"));
        Assert.Throws<ArgumentException>(() => MediaPlayer.Audio("/a.mp3", " "));
    }
}
