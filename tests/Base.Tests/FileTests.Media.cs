using System.Net;
using System.Text;
using Base.Accounts;
using Base.Web;
using Base.Web.Files;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

// Sound, video and HEIC (FILE-02, FILE-03, decision 921): the first bytes, what an app takes, inline and ranges, and who may ask for a range.
public partial class FileTests
{
    private static byte[] B(string latin1) => Encoding.Latin1.GetBytes(latin1);

    private static byte[] Ftyp(string major, params string[] compatible)
    {
        var box = new List<byte> { 0, 0, 0, (byte)(16 + 4 * compatible.Length) };
        box.AddRange(B("ftyp" + major + "\0\0\0\0" + string.Concat(compatible)));
        box.AddRange(new byte[40]);
        return [.. box];
    }

    private static byte[] Mp3Frames() => [0xFF, 0xFB, 0x90, 0x00, .. new byte[413], 0xFF, 0xFB, 0x90, 0x00, .. new byte[40]];

    private static byte[] Ogg(string packet) => [.. B("OggS\0\u0002"), .. new byte[20], 1, (byte)packet.Length, .. B(packet)];

    private static byte[] Ebml(string docType, string tracks = "") =>
    [
        0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x82, (byte)(0x80 | docType.Length), .. B(docType), 0x18, 0x53, 0x80, 0x67, 0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        .. tracks.Length == 0 ? [] : (byte[])[0x16, 0x54, 0xAE, 0x6B, (byte)(0x80 | tracks.Length), .. B(tracks)],
    ];

    public static TheoryData<string, byte[]> Signatures() => new()
    {
        { "audio/mpeg", [.. B("ID3\u0004\0\0\0\0\u0001\0"), .. new byte[20]] },
        { "audio/mpeg", Mp3Frames() },
        { "audio/mp4", Ftyp("M4A ", "mp42", "isom") },
        { "audio/ogg", Ogg("OpusHead\u0001\u0002") },
        { "audio/ogg", Ogg("\u0001vorbis\0\0\0\0") },
        { "audio/wav", [.. B("RIFF\u0024\0\0\0WAVEfmt \u0010\0\0\0"), .. new byte[20]] },
        { "audio/webm", Ebml("webm", "\u0086\u0086A_OPUS") },
        { "video/webm", Ebml("webm", "\u0086\u0085V_VP9\u0086\u0086A_OPUS") },
        { "video/webm", Ebml("webm") },
        { "video/x-matroska", Ebml("matroska", "\u0086\u0086A_OPUS") },
        { "video/mp4", Ftyp("isom", "avc1") },
        { "video/mp4", Ftyp("mp42") },
        { "video/quicktime", Ftyp("qt  ") },
        { "image/heic", Ftyp("heic", "mif1") },
        { "image/heic", Ftyp("heix") },
        { "image/heic", Ftyp("mif1", "heic") },
        { "image/heif", Ftyp("mif1") },
        { "image/heif", Ftyp("msf1", "hevc") },
    };

    [Theory]
    [MemberData(nameof(Signatures))]
    public void Sound_video_and_heic_are_known_by_their_first_bytes_and_a_cut_off_head_is_not(string type, byte[] head)
    {
        Assert.Equal(type, FileKinds.Sniff(head));
        // the start alone never names a type a player is given: what is cut off before the signature is whole stays binary or text
        for (var n = 0; n < 8; n++) Assert.DoesNotMatch("^(audio|video|image/hei)", FileKinds.Sniff(head.AsSpan(0, n)));
    }

    [Fact]
    public void What_looks_a_bit_like_sound_or_video_is_not_taken_for_it()
    {
        foreach (var head in new[]
        {
            B("ID3 is the tag of an MP3, and this is a note about it."),
            B("OggS is a word. RIFF....WAVE is another."),
            B("RIFFxxxxWAVEfmt <script>alert(1)</script>"),
            B("    ftypisom<!doctype html><script>alert(1)</script>"),
            B("ID3<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>"),
            B("ID3;alert(document.cookie)//"),
        })
            Assert.Equal("text/plain", FileKinds.Sniff(head));
        foreach (var head in new[]
        {
            [0xFF, 0xFE, .. B("h\0t\0m\0l\0")],                               // UTF-16 text is layer I, not MP3
            [0xFF, 0xFB, 0x90, 0x00],                                          // a frame header without its frame
            [0xFF, 0xFB, 0x90, 0x00, .. new byte[500]],                       // no second frame where it must be
            [0xFF, 0xFB, 0x00, 0x00, .. new byte[600]],                       // no bit rate
            [.. B("ID3\u0009\0\0\0\0\u0001\0"), 0, 0],                         // no such tag version
            [.. B("RIFF\u0024\0\0\0AVI LIST"), 0, 0],
            Ftyp("avif", "mif1"),
            Ftyp("mif1", "avif"),
            Ftyp("zzzz", "isom"),
            [0, 0, 0, 0x10, .. B("ftyp")],                                     // the box is not whole
            [0, 0, 0x10, 0, .. B("ftypisom"), 0, 0, 0, 0],                     // a box larger than the head
            Ogg("\u0080theora"),
            Ebml("other"),
            new byte[64],
        })
            Assert.Equal("application/octet-stream", FileKinds.Sniff(head));
        // a list of tracks that the head does not hold whole decides nothing: video
        Assert.Equal("video/webm", FileKinds.Sniff(Ebml("webm", "\u0086\u0086A_OPUS")[..^3]));
        var random = new Random(921);
        var noise = new byte[512];
        for (var i = 0; i < 20_000; i++)
        {
            random.NextBytes(noise);
            Assert.DoesNotMatch("^(audio|video|image/hei)", FileKinds.Sniff(noise));
        }
    }

    [Fact]
    public void Only_what_an_app_declares_is_kept_as_sound_video_or_heic_and_heic_is_never_inline_or_a_picture_to_decode()
    {
        var mp4 = Ftyp("isom");
        Assert.Equal("application/octet-stream", FileKinds.Kept(mp4, FileMedia.None));
        Assert.Equal("application/octet-stream", FileKinds.Kept(mp4, FileMedia.Sound | FileMedia.Heic));
        Assert.Equal("video/mp4", FileKinds.Kept(mp4, FileMedia.Video));
        Assert.Equal("application/octet-stream", FileKinds.Kept(Mp3Frames(), FileMedia.Video));
        Assert.Equal("audio/mpeg", FileKinds.Kept(Mp3Frames(), FileMedia.Sound));
        Assert.Equal("image/heic", FileKinds.Kept(Ftyp("heic"), FileMedia.Heic));
        Assert.Equal("image/png", FileKinds.Kept(Png, FileMedia.None));
        Assert.Equal(FileMedia.None, new FilesOptions().Media);
        foreach (var heic in new[] { "image/heic", "image/heif" })
        {
            Assert.DoesNotContain(heic, FileKinds.Inline);
            Assert.False(FileKinds.IsImage(heic));
            Assert.False(FileThumbnails.Wants(heic));
        }
        Assert.All(FileKinds.Inline, t => Assert.True(FileKinds.IsImage(t) || FileKinds.IsAudio(t) || FileKinds.IsVideo(t) || t == "application/pdf"));
    }

    private static BaseAppOptions AllMedia(BaseAppOptions o) => o with { Files = o.Files! with { Media = FileMedia.Sound | FileMedia.Video | FileMedia.Heic } };

    [Fact]
    public async Task An_app_that_declares_nothing_keeps_sound_video_and_heic_as_binary_downloads()
    {
        await using var w = await World.CreateAsync();
        foreach (var bytes in new[] { Ftyp("isom"), Mp3Frames(), Ftyp("heic") })
        {
            await w.UploadAsync(w.Ann, bytes, "m.mp4", "video/mp4");
            var id = await w.LastFileAsync();
            var r = await w.GetAsync($"/files/{id}?inline=1", w.Ann);
            Assert.Equal("application/octet-stream", r.Content.Headers.ContentType!.MediaType);
            Assert.Equal("attachment", r.Content.Headers.ContentDisposition!.DispositionType);
        }
        var saved = await SaverOf(w).SaveAsync(w.Ann.Id, new MemoryStream(Ftyp("isom")), "v.mp4", ct: Ct);
        Assert.Equal("application/octet-stream", saved.Value.MediaType);
    }

    [Fact]
    public async Task An_app_that_declares_them_plays_video_inline_and_downloads_heic_and_a_polyglot_is_only_a_video()
    {
        await using var w = await World.CreateAsync(AllMedia);
        var polyglot = (byte[])[.. Ftyp("isom"), .. B("<!doctype html><script>alert(1)</script>")];
        await w.UploadAsync(w.Ann, polyglot, "x.html", "text/html");
        var video = await w.LastFileAsync();
        var r = await w.GetAsync($"/files/{video}?inline=1", w.Ann);
        Assert.Equal("inline", r.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("video/mp4", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("sandbox", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(r.Headers.CacheControl!.NoStore && r.Headers.CacheControl.Private);
        Assert.Equal("bytes", r.Headers.AcceptRanges.Single());

        await w.UploadAsync(w.Ann, Ftyp("heic"), "p.heic", "image/heic");
        var heic = await w.LastFileAsync();
        var h = await w.GetAsync($"/files/{heic}?inline=1", w.Ann);
        Assert.Equal("image/heic", h.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", h.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync($"/files/{heic}/thumb", w.Ann)).StatusCode);

        var saved = await SaverOf(w).SaveAsync(w.Ann.Id, new MemoryStream(Mp3Frames()), "s.mp3", ct: Ct);
        Assert.Equal("audio/mpeg", saved.Value.MediaType);
    }

    [Fact]
    public async Task A_video_answers_one_range_and_every_range_and_tag_is_asked_for_by_the_reader_alone()
    {
        await using var w = await World.CreateAsync(AllMedia);
        var bytes = new byte[1000];
        Ftyp("isom").CopyTo(bytes, 0);
        for (var i = 100; i < bytes.Length; i++) bytes[i] = (byte)(i % 251);
        await w.UploadAsync(w.Ann, bytes, "v.mp4", "video/mp4");
        var url = $"/files/{await w.LastFileAsync()}?inline=1";

        foreach (var (range, from, to) in new[] { ("bytes=0-99", 0, 100), ("bytes=400-499", 400, 500), ("bytes=-100", 900, 1000), ("bytes=990-", 990, 1000) })
        {
            var part = await w.GetAsync(url, w.Ann, ("Range", range));
            Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
            Assert.Equal(bytes[from..to], await part.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal($"bytes {from}-{to - 1}/1000", part.Content.Headers.ContentRange!.ToString());
            Assert.Equal("video/mp4", part.Content.Headers.ContentType!.MediaType);
            Assert.Equal("nosniff", part.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.True(part.Headers.CacheControl!.NoStore);
        }
        var past = await w.GetAsync(url, w.Ann, ("Range", "bytes=1000-1100"));
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, past.StatusCode);
        Assert.Equal("bytes */1000", past.Content.Headers.ContentRange!.ToString());
        var several = await w.GetAsync(url, w.Ann, ("Range", "bytes=0-1,5-6"));
        Assert.Equal(HttpStatusCode.OK, several.StatusCode);
        Assert.Equal(bytes, await several.Content.ReadAsByteArrayAsync(Ct));

        var tag = several.Headers.ETag!.Tag;
        foreach (var headers in new[] { ("Range", "bytes=0-99"), ("Range", "bytes=1000-"), ("If-None-Match", tag), ("If-None-Match", "*") })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(url, w.Ben, headers)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await w.GetAsync(url, null, headers)).StatusCode);
        }
    }
}
