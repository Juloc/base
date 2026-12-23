using System.Net;
using Base.Web;
using Base.Web.Files;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Builder;

namespace Base.Tests;

/// <summary>An app's own file answers (FILE-03, decision 921): ranges of sound and video, HEIC as a download, and a derived picture the browser may keep.</summary>
public class FileAnswerMediaTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Bytes = [.. Enumerable.Range(0, 1000).Select(i => (byte)(i % 251))];

    private static async Task<(StartAppKit Kit, TestPerson Member)> StartAsync(TestDb db)
    {
        var kit = await StartAppKit.StartAsync(db, options: o => o with { RawDoors = [new RawDoor("GET", "/media/{what}", DoorProof.Session)] }, map: app =>
            app.MapGet("/media/{what}", (HttpContext ctx, string what) => FileAnswer.GuardedAsync(ctx, "items.read", (_, _) => Task.FromResult<Base.Core.Result<FileAnswer>>(what switch
            {
                "video" => FileAnswer.Stream(new MemoryStream(Bytes), "video/mp4"),
                "sound" => FileAnswer.Bytes(Bytes, "audio/mpeg"),
                "heic" => FileAnswer.Bytes(Bytes, "image/heic"),
                "thumb" => FileAnswer.Bytes(Bytes, "image/webp").Keep("abc123.256", TimeSpan.FromDays(1)),
                "original" => FileAnswer.Bytes(Bytes, "image/webp"),
                _ => Base.Core.Error.NotFound(),
            }))).ExcludeFromDescription());
        return (kit, await kit.AddPersonAsync("Test Member", "member"));
    }

    private static Task<HttpResponseMessage> Get(StartAppKit kit, string url, string? token, string? header = null, string? value = null)
    {
        var request = kit.Get(url, token);
        if (header is not null) request.Headers.TryAddWithoutValidation(header, value);
        return kit.Client.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData("video")]
    [InlineData("sound")]
    public async Task Sound_and_video_of_an_app_answer_a_range(string what)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member) = await StartAsync(db);
        await using var _ = kit;
        var part = await Get(kit, "/media/" + what, member.Token, "Range", "bytes=10-19");
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(Bytes[10..20], await part.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("bytes 10-19/1000", part.Content.Headers.ContentRange!.ToString());
        Assert.Equal("nosniff", part.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("inline", part.Content.Headers.ContentDisposition!.DispositionType);
        Assert.True(part.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, (await Get(kit, "/media/" + what, member.Token, "Range", "bytes=5000-")).StatusCode);
        var whole = await Get(kit, "/media/" + what, member.Token);
        Assert.Equal("bytes", whole.Headers.AcceptRanges.Single());
        Assert.Equal(Bytes, await whole.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(kit, "/media/" + what, null, "Range", "bytes=10-19")).StatusCode);
    }

    [Fact]
    public async Task A_derived_picture_is_kept_with_a_strong_tag_and_304_and_the_guard_runs_first_and_an_original_is_never_stored()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, member) = await StartAsync(db);
        await using var _ = kit;
        var first = await Get(kit, "/media/thumb", member.Token);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("private, max-age=86400", string.Join(", ", first.Headers.GetValues("Cache-Control")).Replace("max-age=86400, private", "private, max-age=86400"));
        Assert.Equal("\"abc123.256\"", first.Headers.ETag!.Tag);
        Assert.False(first.Headers.ETag.IsWeak);
        foreach (var match in new[] { "\"abc123.256\"", "W/\"abc123.256\"", "\"old\", \"abc123.256\"" })
        {
            var again = await Get(kit, "/media/thumb", member.Token, "If-None-Match", match);
            Assert.Equal(HttpStatusCode.NotModified, again.StatusCode);
            Assert.Empty(await again.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal("nosniff", again.Headers.GetValues("X-Content-Type-Options").Single());
        }
        Assert.Equal(HttpStatusCode.OK, (await Get(kit, "/media/thumb", member.Token, "If-None-Match", "\"old\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(kit, "/media/thumb", null, "If-None-Match", "\"abc123.256\"")).StatusCode);
        var guest = await kit.AddPersonAsync("Test Guest", "guest");
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(kit, "/media/thumb", guest.Token, "If-None-Match", "\"abc123.256\"")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(kit, "/media/gone", member.Token, "If-None-Match", "*")).StatusCode);

        var original = await Get(kit, "/media/original", member.Token, "If-None-Match", "*");
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.True(original.Headers.CacheControl!.NoStore);
        Assert.Null(original.Headers.ETag);
        var heic = await Get(kit, "/media/heic", member.Token);
        Assert.Equal("attachment", heic.Content.Headers.ContentDisposition!.DispositionType);
    }

    [Fact]
    public void Only_a_picture_shown_inline_may_be_kept()
    {
        Assert.Throws<InvalidOperationException>(() => FileAnswer.Bytes([1], "video/mp4").Keep("v", TimeSpan.FromDays(1)));
        Assert.Throws<InvalidOperationException>(() => FileAnswer.Bytes([1], "image/heic").Keep("v", TimeSpan.FromDays(1)));
        Assert.Throws<InvalidOperationException>(() => FileAnswer.Bytes([1], "image/webp", "a.webp").Keep("v", TimeSpan.FromDays(1)));
        Assert.Throws<ArgumentException>(() => FileAnswer.Bytes([1], "image/webp").Keep("a\"b", TimeSpan.FromDays(1)));
        Assert.Throws<ArgumentException>(() => FileAnswer.Bytes([1], "image/webp").Keep("", TimeSpan.FromDays(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => FileAnswer.Bytes([1], "image/webp").Keep("v", TimeSpan.FromDays(31)));
    }
}
