using System.Net;
using System.Text;
using Base.Accounts;
using Base.Web.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Base.Tests;

// The thumbnails of pictures (FILE-06, decision 410): one made beside the bytes, none for what is too large or no picture, only the reader of the file gets it, and it goes with the file.
public partial class FileTests
{
    private static byte[] Picture(int width = 800, int height = 400, string ending = ".png") => (NetVips.Image.Black(width, height) + 120).WriteToBuffer(ending);

    private static FileThumbnails Thumbs(World w) => w.Kit.App.Services.GetServices<IHostedService>().OfType<FileThumbnails>().Single();

    /// <summary>A PNG that is one pixel and whose header says it is <paramref name="side"/> by <paramref name="side"/> (the checksum is made again, so the decoder accepts the header and believes the size).</summary>
    private static byte[] ForgedPng(uint side)
    {
        var png = NetVips.Image.Black(1, 1).WriteToBuffer(".png");
        foreach (var (at, value) in new[] { (16, side), (20, side) })
        {
            png[at] = (byte)(value >> 24); png[at + 1] = (byte)(value >> 16); png[at + 2] = (byte)(value >> 8); png[at + 3] = (byte)value;
        }
        var crc = 0xFFFFFFFFu;                       // CRC-32 of the chunk type and the 13 bytes of IHDR (bytes 12 to 28)
        for (var i = 12; i < 29; i++)
        {
            crc ^= png[i];
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        crc = ~crc;
        png[29] = (byte)(crc >> 24); png[30] = (byte)(crc >> 16); png[31] = (byte)(crc >> 8); png[32] = (byte)crc;
        return png;
    }

    [Fact]
    public async Task A_picture_gets_a_small_webp_thumbnail_beside_its_bytes_and_the_owner_reads_it_with_strict_headers()
    {
        await using var w = await World.CreateAsync();
        var big = Picture();
        await w.UploadAsync(w.Ann, big, "p.png", "image/png");
        var id = await w.LastFileAsync();
        await Thumbs(w).DrainAsync(Ct);
        var disk = new FileDisk(w.Data);
        Assert.True(File.Exists(disk.ThumbPathOf(id)));
        Assert.Equal(0L, await w.Db.ScalarAsync<long>("select count(*) from files where id <> $1", id));
        var r = await w.GetAsync($"/files/{id}/thumb", w.Ann);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("image/webp", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("private", r.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        var bytes = await r.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal("WEBP", Encoding.ASCII.GetString(bytes, 8, 4));
        Assert.Equal("VP8 ", Encoding.ASCII.GetString(bytes, 12, 4));           // the size of a lossy WebP is in its first frame header (14 bits each; libvips may not load a buffer here: the loaders are blocked, FILE-06)
        Assert.Equal(FileThumbnails.Side, (bytes[26] | bytes[27] << 8) & 0x3FFF);               // the longest side
        Assert.Equal(FileThumbnails.Side / 2, (bytes[28] | bytes[29] << 8) & 0x3FFF);
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.GetAsync($"/files/{id}/thumb")).StatusCode);       // no session: no thumbnail
    }

    [Fact]
    public async Task A_picture_above_the_pixel_cap_garbage_with_a_picture_type_and_a_loader_that_is_not_ours_get_no_thumbnail_and_nothing_crashes()
    {
        await using var w = await World.CreateAsync();
        var thumbs = Thumbs(w);
        var disk = new FileDisk(w.Data);
        var cases = new Dictionary<string, byte[]>
        {
            ["forged.png"] = ForgedPng(60000),                                               // 3.6 gigapixels by its header, one pixel of data
            ["garbage.png"] = [.. Png, .. new byte[500]],
            ["vector.svg"] = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10'/></svg>"u8.ToArray(),       // not a type of FILE-02, and libvips must not load it either
            ["scan.tif"] = NetVips.Image.Black(10, 10).WriteToBuffer(".tif"),
        };
        foreach (var (name, bytes) in cases)
        {
            await w.UploadAsync(w.Ann, bytes, name, "image/png");
            var id = await w.LastFileAsync();
            await thumbs.DrainAsync(Ct);
            Assert.False(await thumbs.MakeAsync(id, disk.PathOf(id), Ct), name);             // asked directly, whatever the type said: refused, never thrown
            Assert.False(File.Exists(disk.ThumbPathOf(id)), name);
            var door = await w.GetAsync($"/files/{id}/thumb", w.Ann);
            if (name.EndsWith(".png", StringComparison.Ordinal))
            {
                Assert.Equal(HttpStatusCode.OK, door.StatusCode);                                        // a picture without a thumbnail gets the picture icon, not a 404 (the list already wrote its <img>)
                Assert.Equal("image/svg+xml", door.Content.Headers.ContentType!.MediaType);
            }
            else Assert.Equal(HttpStatusCode.NotFound, door.StatusCode);                                 // sniffed as another type (svg, tif): not a picture of FILE-02, nothing to show
            Assert.Equal(HttpStatusCode.OK, (await w.GetAsync($"/files/{id}", w.Ann)).StatusCode);       // the file itself is as it was
        }
    }

    [Fact]
    public async Task Another_person_gets_the_same_not_found_for_a_thumbnail_as_for_a_file_that_is_not_there()
    {
        await using var w = await World.CreateAsync();
        await w.UploadAsync(w.Ann, Picture(), "p.png", "image/png");
        var id = await w.LastFileAsync();
        await Thumbs(w).DrainAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, (await w.GetAsync($"/files/{id}/thumb", w.Ann)).StatusCode);
        var other = await w.GetAsync($"/files/{id}/thumb", w.Ben);
        var none = await w.GetAsync($"/files/{Guid.NewGuid()}/thumb", w.Ben);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(await none.Content.ReadAsStringAsync(Ct), await other.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_thumbnail_goes_with_its_file_when_the_upkeep_removes_it_and_a_thumbnail_without_a_file_is_never_taken_for_a_stray()
    {
        await using var w = await World.CreateAsync();
        await w.UploadAsync(w.Ann, Picture(), "p.png", "image/png");
        var id = await w.LastFileAsync();
        await Thumbs(w).DrainAsync(Ct);
        var disk = new FileDisk(w.Data);
        Assert.True(File.Exists(disk.ThumbPathOf(id)));
        Assert.DoesNotContain(disk.Stored(DateTime.UtcNow.AddDays(1)), s => s.Path.EndsWith(".thumb", StringComparison.Ordinal));      // the sweep never lists it as a file of its own

        await w.Kit.SendFormAsync($"/files/{id}/delete", w.Ann.Who);
        Assert.Equal(HttpStatusCode.NotFound, (await w.GetAsync($"/files/{id}/thumb", w.Ann)).StatusCode);       // gone at once for the reader
        var worker = w.Kit.App.Services.GetServices<IHostedService>().OfType<FilePurgeWorker>().Single();
        w.Kit.Accounts.Clock.Advance(FileRules.PurgeAfter + TimeSpan.FromMinutes(1));
        Assert.Equal(1, (await worker.RunOnceAsync(Ct)).Purged);
        Assert.Empty(w.Kept());                                                                              // neither the bytes nor the thumbnail
    }
}
