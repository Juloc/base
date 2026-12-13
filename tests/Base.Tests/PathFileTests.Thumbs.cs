using System.Net;
using System.Text;
using Base.Web;
using Base.Web.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Base.Tests;

// The thumbnails of the pictures an app reaches by path (FILE-08, decision 686): WebP with strict headers, a 304 for the tag, one 404 for everything else, nothing shared between two people, the sweep.
public partial class PathFileTests
{
    private static string Thumb(string place, string path) => Base.Ui.PathFilePaths.Thumb(place, path);

    [Fact]
    public async Task A_path_thumbnail_is_webp_with_strict_headers_and_a_304_for_its_tag()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/pics/a b.png", Picture());
        var url = Thumb("mine", "/pics/a b.png");
        var r = await w.GetAsync(url, w.Ann);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("image/webp", r.Content.Headers.ContentType!.MediaType);
        Assert.True(r.Headers.CacheControl!.Private);
        Assert.Equal(TimeSpan.FromDays(1), r.Headers.CacheControl.MaxAge);
        Assert.Equal("Cookie", Assert.Single(r.Headers.Vary));
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("default-src 'none'; sandbox", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("same-origin", r.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Contains("Cookie", r.Headers.Vary);
        var etag = r.Headers.ETag!.Tag;
        var entry = (await w.Files.StatAsync(w.Ann.Id, "mine", "/pics/a b.png", PathUse.Thumb, Ct))!;
        Assert.Equal(PathThumbs.EtagOf(PathThumbs.KeyOf(w.Ann.Id, "mine", "/pics/a b.png", entry.Size, entry.Modified)), etag);
        Assert.Matches("^\"[0-9a-f]{32}\"$", etag);
        var bytes = await r.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal("WEBP", Encoding.ASCII.GetString(bytes, 8, 4));
        Assert.Equal(PathThumbs.Side, (bytes[26] | bytes[27] << 8) & 0x3FFF);                // the longest side of a lossy WebP is in its first frame header
        Assert.Equal(PathThumbs.Side / 2, (bytes[28] | bytes[29] << 8) & 0x3FFF);
        // the cache holds exactly this one, under the hash and nowhere inside the place
        var cached = Assert.Single(w.CacheFiles());
        Assert.Equal(PathThumbs.KeyOf(w.Ann.Id, "mine", "/pics/a b.png", entry.Size, entry.Modified) + ".webp", Path.GetFileName(cached));
        Assert.Empty(Directory.Exists(Path.Combine(w.Data, "cache", "tmp")) ? Directory.GetFiles(Path.Combine(w.Data, "cache", "tmp")) : []);

        // the tag the browser has: 304 before the file is opened (the app is asked to look, never to open)
        var opens = w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal));
        var again = await w.GetAsync(url, w.Ann, ("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.NotModified, again.StatusCode);
        Assert.Equal(etag, again.Headers.ETag!.Tag);
        Assert.Equal(opens, w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)));
        Assert.Equal(HttpStatusCode.NotModified, (await w.GetAsync(url, w.Ann, ("If-None-Match", "\"zzz\", W/" + etag))).StatusCode);       // a list, a weak mark
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(url, w.Ann, ("If-None-Match", "\"zzz\""))).StatusCode);                              // another tag: the picture again, from the cache
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(url, w.Ann, ("If-None-Match", "*"))).StatusCode);                                   // "any" is no match
        Assert.Equal(opens, w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)));                                          // the cache served them

        // no session: no thumbnail, and the app is not asked
        var asked = w.Files.Asked.Count;
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.GetAsync(url)).StatusCode);
        Assert.Equal(asked, w.Files.Asked.Count);

        // a file that changed is another thumbnail
        await Task.Delay(20, Ct);
        w.Files.Put(w.Ann.Id, "mine", "/pics/a b.png", Picture(400, 800));
        File.SetLastWriteTimeUtc(w.Files.FileOf(w.Ann.Id, "mine", "/pics/a b.png"), DateTime.UtcNow.AddMinutes(5));
        var changed = await w.GetAsync(url, w.Ann, ("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(etag, changed.Headers.ETag!.Tag);
        Assert.Equal(2, w.CacheFiles().Length);
    }

    [Fact]
    public async Task A_folder_a_non_picture_and_a_path_the_app_refuses_are_the_same_404()
    {
        await using var w = await PWorld.CreateAsync();
        var ann = w.Ann.Id;
        w.Files.Put(ann, "mine", "/dir/inner.png", Picture());
        w.Files.Put(ann, "mine", "/note.png", "this is no picture, whatever its name says"u8.ToArray());
        w.Files.Put(ann, "mine", "/vector.png", "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10'/></svg>"u8.ToArray());
        w.Files.Put(ann, "mine", "/scan.png", NetVips.Image.Black(10, 10).WriteToBuffer(".tif"));
        w.Files.Put(ann, "mine", "/archive.png", Zip);
        w.Files.Put(ann, "mine", "/empty.png", []);
        w.Files.Put(ann, "mine", "/ok.png", Picture(64, 64));
        w.Files.Put(ann, "mine", "/big.png", Picture(2000, 1000));
        w.Files.Put(ann, "rootfs", "/ok.png", Picture(64, 64));
        w.Files.Put(ann, "mine", "/forged.png", ForgedPng(60000));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/ok.png"), w.Ann)).StatusCode);       // the control: this one is a picture

        var refused = new List<(string Name, string Url)>
        {
            ("a folder", Thumb("mine", "/dir")), ("a folder with a slash", Thumb("mine", "/dir/")), ("a text named png", Thumb("mine", "/note.png")), ("svg named png", Thumb("mine", "/vector.png")), ("a tiff named png", Thumb("mine", "/scan.png")),
            ("a zip named png", Thumb("mine", "/archive.png")), ("empty", Thumb("mine", "/empty.png")), ("missing", Thumb("mine", "/nothing.png")), ("a place the app does not allow", Thumb("rootfs", "/ok.png")),
            ("an unknown place", Thumb("elsewhere", "/ok.png")), ("a bad place", Thumb("../mine", "/ok.png")), ("dot dot", Thumb("mine", "/dir/../ok.png")), ("backslash", Thumb("mine", "\\ok.png")), ("no slash", Thumb("mine", "ok.png")),
            ("the root", Thumb("mine", "/")), ("a control character", Thumb("mine", "/ok\u0001.png")), ("a forged header of 3.6 gigapixels", Thumb("mine", "/forged.png")),
            ("no place", "/paths/thumb?path=%2Fok.png"), ("no path", "/paths/thumb?place=mine"), ("nothing", "/paths/thumb"),
            ("two places", "/paths/thumb?place=mine&place=shared&path=%2Fok.png"), ("two paths", "/paths/thumb?place=mine&path=%2Fok.png&path=%2Fnote.png"),
        };
        string? first = null;
        foreach (var (name, url) in refused)
        {
            var r = await w.GetAsync(url, w.Ann);
            Assert.True(r.StatusCode == HttpStatusCode.NotFound, $"{name}: {(int)r.StatusCode}");
            var body = await r.Content.ReadAsStringAsync(Ct);
            first ??= body;
            Assert.Equal(first, body);                                                              // the same words, nothing says why
            Assert.Null(r.Headers.ETag);
        }
        // a file over the app's size limit, and a fault of the app, are the same 404
        w.Files.MaxSize = 1000;
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(Thumb("mine", "/big.png"), w.Ann)).StatusCode);
        w.Files.MaxSize = long.MaxValue;
        w.Files.Throws = true;
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(Thumb("mine", "/big.png"), w.Ann)).StatusCode);
        w.Files.Throws = false;
        // the app is never asked with what the base refuses itself
        Assert.DoesNotContain(w.Files.Asked, a => a.Contains("..") || a.Contains('\\') || a.Contains('\u0001') || a.Contains("../mine") || a.EndsWith(" /", StringComparison.Ordinal));
        // none of them left a thumbnail or a temporary file; only the control picture has one
        Assert.Single(w.CacheFiles());
        Assert.Empty(Directory.Exists(Path.Combine(w.Data, "cache", "tmp")) ? Directory.GetFiles(Path.Combine(w.Data, "cache", "tmp")) : []);
    }

    [Fact]
    public async Task Two_people_never_share_a_cached_thumbnail_of_the_same_path()
    {
        await using var w = await PWorld.CreateAsync();
        // the same place and path is a different file for each of them ("mine"), and one file for both ("shared")
        w.Files.Put(w.Ann.Id, "mine", "/p.png", Picture(600, 300));
        w.Files.Put(w.Ben.Id, "mine", "/p.png", Picture(300, 600));
        w.Files.Put(w.Ann.Id, "shared", "/s.png", Picture(600, 300));
        var a = await w.GetAsync(Thumb("mine", "/p.png"), w.Ann);
        var b = await w.GetAsync(Thumb("mine", "/p.png"), w.Ben);
        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        Assert.NotEqual(a.Headers.ETag!.Tag, b.Headers.ETag!.Tag);
        var (da, db) = (await a.Content.ReadAsByteArrayAsync(Ct), await b.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(PathThumbs.Side, (da[26] | da[27] << 8) & 0x3FFF);                       // ann's is wide
        Assert.Equal(PathThumbs.Side, (db[28] | db[29] << 8) & 0x3FFF);                       // ben's is tall
        Assert.Equal(2, w.CacheFiles().Length);
        Assert.NotEqual(PathThumbs.KeyOf(w.Ann.Id, "shared", "/s.png", 1, DateTimeOffset.UnixEpoch), PathThumbs.KeyOf(w.Ben.Id, "shared", "/s.png", 1, DateTimeOffset.UnixEpoch));
        // ann's cached thumbnail of a path is never sent to ben when the app says ben may not see it, with her tag or without
        w.Files.Put(w.Ann.Id, "mine", "/only-ann.png", Picture());
        var own = await w.GetAsync(Thumb("mine", "/only-ann.png"), w.Ann);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(Thumb("mine", "/only-ann.png"), w.Ben)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(Thumb("mine", "/only-ann.png"), w.Ben, ("If-None-Match", own.Headers.ETag!.Tag))).StatusCode);
        // and when the file goes away from ann, the cache does not hand it out either
        File.Delete(w.Files.FileOf(w.Ann.Id, "mine", "/only-ann.png"));
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync(Thumb("mine", "/only-ann.png"), w.Ann)).StatusCode);
    }

    [Fact]
    public async Task The_sweep_takes_old_thumbnails_and_temp_leftovers_and_nothing_else()
    {
        await using var w = await PWorld.CreateAsync();
        Assert.Single(w.Kit.App.Services.GetServices<IHostedService>().OfType<PathThumbSweeper>());
        var thumbs = w.Service<PathThumbs>();
        var cache = Path.Combine(w.Data, "cache");
        var folder = Path.Combine(cache, "path-thumbs");
        var temp = Path.Combine(cache, "tmp");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(temp);
        Directory.CreateDirectory(Path.Combine(cache, "other"));
        Directory.CreateDirectory(Path.Combine(w.Data, "files"));
        var now = w.Now.UtcDateTime;
        string Make(string path, TimeSpan age, TimeSpan? accessAge = null)
        {
            File.WriteAllBytes(path, [1, 2, 3]);
            File.SetLastWriteTimeUtc(path, now - age);
            File.SetLastAccessTimeUtc(path, now - (accessAge ?? age));
            return path;
        }
        var old = Make(Path.Combine(folder, new string('a', 64) + ".webp"), TimeSpan.FromDays(31));
        var fresh = Make(Path.Combine(folder, new string('b', 64) + ".webp"), TimeSpan.FromDays(29));
        var usedByRead = Make(Path.Combine(folder, new string('c', 64) + ".webp"), TimeSpan.FromDays(60), TimeSpan.FromDays(2));
        var stranger = Make(Path.Combine(folder, "notes.txt"), TimeSpan.FromDays(400));
        var oldTemp = Make(Path.Combine(temp, "pt-left-over.src"), TimeSpan.FromHours(2));
        var freshTemp = Make(Path.Combine(temp, "pt-in-use.src"), TimeSpan.FromMinutes(10));
        var elsewhere = Make(Path.Combine(cache, "other", "x.webp"), TimeSpan.FromDays(400));
        var storedFile = Make(Path.Combine(w.Data, "files", "0123"), TimeSpan.FromDays(400));
        var appsFile = Make(Path.Combine(w.Data, "keep.webp"), TimeSpan.FromDays(400));
        thumbs.Sweep();
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(oldTemp));
        foreach (var kept in new[] { fresh, usedByRead, stranger, freshTemp, elsewhere, storedFile, appsFile }) Assert.True(File.Exists(kept), kept);
        // a thumbnail that is asked for stays: its time moves up
        w.Files.Put(w.Ann.Id, "mine", "/p.png", Picture(64, 64));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/p.png"), w.Ann)).StatusCode);
        var made = Assert.Single(w.CacheFiles(), f => !new[] { fresh, usedByRead, stranger }.Contains(f));
        File.SetLastWriteTimeUtc(made, now.AddDays(-40));
        File.SetLastAccessTimeUtc(made, now.AddDays(-40));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/p.png"), w.Ann)).StatusCode);
        thumbs.Sweep();
        Assert.True(File.Exists(made));
    }

    [Fact]
    public async Task A_person_asks_at_most_600_times_a_minute_and_another_person_is_not_in_the_way()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/p.png", Picture(64, 64));
        w.Files.Put(w.Ben.Id, "mine", "/p.png", Picture(64, 64));
        var thumbs = w.Service<PathThumbs>();
        for (var i = 0; i < PathThumbs.PerMinute; i++) Assert.Null((await thumbs.AskAsync(w.Ann.Id, "mine", "/p.png", null, Ct)).Error);
        var wait = (await thumbs.AskAsync(w.Ann.Id, "mine", "/p.png", null, Ct)).Error!;
        Assert.Equal("paths.rate_limited", wait.Code);
        Assert.Equal(Base.Core.ErrorKind.TooMany, wait.Kind);
        Assert.InRange(wait.RetryAfter, 1, 60);
        Assert.Null((await thumbs.AskAsync(w.Ben.Id, "mine", "/p.png", null, Ct)).Error);
        var door = await w.GetAsync(Thumb("mine", "/p.png"), w.Ann);                               // the door says the same
        Assert.Equal(HttpStatusCode.TooManyRequests, door.StatusCode);
        Assert.Contains("Too many requests", await door.Content.ReadAsStringAsync(Ct));
        w.Kit.Accounts.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/p.png"), w.Ann)).StatusCode);
    }

    [Fact]
    public async Task At_most_two_thumbnails_are_made_at_once_the_next_waits_and_is_told_to_wait_and_a_person_holds_at_most_16_open()
    {
        await using var w = await PWorld.CreateAsync();
        var thumbs = w.Service<PathThumbs>();
        for (var i = 0; i < 20; i++) w.Files.Put(w.Ann.Id, "mine", $"/p{i}.png", Picture(64 + i, 64));
        w.Files.Put(w.Ben.Id, "mine", "/b.png", Picture(64, 64));
        w.Files.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        thumbs.WaitFor = TimeSpan.FromMilliseconds(300);
        // two renders hold the two turns (the app has been asked to open and has not answered); a third is not given its turn and is told to wait
        var first = w.GetAsync(Thumb("mine", "/p0.png"), w.Ann);
        var second = w.GetAsync(Thumb("mine", "/p1.png"), w.Ann);
        await Until(() => w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)) == 2);
        var third = await w.GetAsync(Thumb("mine", "/p2.png"), w.Ann);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Contains("too many thumbnails", await third.Content.ReadAsStringAsync(Ct));
        Assert.NotNull(third.Headers.RetryAfter);
        Assert.Equal(2, w.Files.Asked.Count(a => a.StartsWith("open", StringComparison.Ordinal)));                // the app was not asked to open the third
        // another person is not in the way of a place: only the turns are shared, and those are full
        Assert.Equal(HttpStatusCode.TooManyRequests, (await w.GetAsync(Thumb("mine", "/b.png"), w.Ben)).StatusCode);
        w.Files.Hold.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/p2.png"), w.Ann)).StatusCode);          // the turns are given back

        // sixteen places of one person: the 17th is refused at once, whatever the turns do
        w.Files.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        thumbs.WaitFor = TimeSpan.FromSeconds(30);
        var asked = w.Files.Asked.Count(a => a.StartsWith("stat", StringComparison.Ordinal));
        var running = Enumerable.Range(3, 16).Select(i => w.GetAsync(Thumb("mine", $"/p{i}.png"), w.Ann)).ToArray();
        await Until(() => w.Files.Asked.Count(a => a.StartsWith("stat", StringComparison.Ordinal)) - asked == 16);
        await Task.Delay(300, Ct);                                                                               // every one of them has passed the look and holds its place
        var seventeenth = await w.GetAsync(Thumb("mine", "/p19.png"), w.Ann);
        Assert.Equal(HttpStatusCode.TooManyRequests, seventeenth.StatusCode);
        Assert.Contains("too many", await seventeenth.Content.ReadAsStringAsync(Ct));
        w.Files.Hold.SetResult();
        foreach (var r in running) Assert.Equal(HttpStatusCode.OK, (await r).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/p19.png"), w.Ann)).StatusCode);
    }

    [Fact]
    public async Task A_file_opened_with_another_modified_time_than_the_look_gives_no_thumbnail()
    {
        await using var w = await PWorld.CreateAsync();
        w.Files.Put(w.Ann.Id, "mine", "/a.png", Picture(64, 64));
        w.Files.LieAboutModified = TimeSpan.FromSeconds(5);                                        // the file changed between the look and the open
        var changed = await w.GetAsync(Thumb("mine", "/a.png"), w.Ann);
        Assert.Equal(HttpStatusCode.NotFound, changed.StatusCode);
        Assert.Empty(w.CacheFiles());
        w.Files.LieAboutModified = TimeSpan.Zero;
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync(Thumb("mine", "/a.png"), w.Ann)).StatusCode);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(20, Ct);
        Assert.True(condition(), "it did not happen in time");
    }

    /// <summary>A PNG that is one pixel and whose header says it is <paramref name="side"/> by <paramref name="side"/> (the checksum is made again, so the decoder accepts the header and believes the size).</summary>
    private static byte[] ForgedPng(uint side)
    {
        var png = NetVips.Image.Black(1, 1).WriteToBuffer(".png");
        foreach (var (at, value) in new[] { (16, side), (20, side) })
        {
            png[at] = (byte)(value >> 24); png[at + 1] = (byte)(value >> 16); png[at + 2] = (byte)(value >> 8); png[at + 3] = (byte)value;
        }
        var crc = 0xFFFFFFFFu;
        for (var i = 12; i < 29; i++)
        {
            crc ^= png[i];
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        crc = ~crc;
        png[29] = (byte)(crc >> 24); png[30] = (byte)(crc >> 16); png[31] = (byte)(crc >> 8); png[32] = (byte)crc;
        return png;
    }
}
