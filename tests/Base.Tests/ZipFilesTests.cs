using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Base.Core;
using Base.Ui;
using Base.Web.Catalogue;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>One uploaded ZIP (decision 927, SEC-04): what is refused before the app writes anything (bombs, paths, links, encrypted and double files, wrong sizes), what is left out, and the drop that asks for it.</summary>
public class ZipFilesTests
{
    private const int Link = unchecked((int)0xA1FF0000);

    private static byte[] Zip(Encoding? names, params (string Name, byte[] Data, int Mode)[] entries)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true, names))
            foreach (var (name, data, mode) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                if (mode != 0) entry.ExternalAttributes = mode;
                using var stream = entry.Open();
                stream.Write(data);
            }
        return buffer.ToArray();
    }

    private static byte[] Zip(params string[] names) => Zip(null, [.. names.Select(n => (n, Encoding.UTF8.GetBytes(n), 0))]);

    private static Task<Result<ZipFiles>> Open(byte[] zip, UploadLimits? limits = null, ZipOptions? options = null) =>
        ZipFiles.OpenAsync(new MemoryStream(zip), limits, options, TestContext.Current.CancellationToken);

    private static async Task<string> Refused(byte[] zip, UploadLimits? limits = null, ZipOptions? options = null)
    {
        var result = await Open(zip, limits, options);
        Assert.False(result.Ok);
        return result.Error!.Code;
    }

    private static async Task<string[]> Paths(byte[] zip, ZipOptions? options = null)
    {
        using var files = (await Open(zip, options: options)).Value;
        return [.. files.Files.Select(f => f.Path)];
    }

    // the place of the first entry's record in the list at the end of the archive
    private static int Record(byte[] zip) => zip.AsSpan().IndexOf("PK\u0001\u0002"u8);

    [Fact]
    public async Task The_files_come_in_the_order_of_the_archive_with_their_paths_lengths_and_bytes_and_the_one_top_folder_is_taken_off()
    {
        var zip = Zip("site/z.html", "site/css/a.css", "site/bilder/Über uns.txt");
        using var files = (await Open(zip)).Value;
        Assert.Equal(["z.html", "css/a.css", "bilder/Über uns.txt"], files.Files.Select(f => f.Path));
        foreach (var file in files.Files)
        {
            await using var stream = file.Open();
            var copy = new MemoryStream();
            await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            Assert.Equal("site/" + file.Path, Encoding.UTF8.GetString(copy.ToArray()));
            Assert.Equal(copy.Length, file.Length);
        }

        Assert.Equal(["site/a", "site/b"], await Paths(Zip("site/a", "site/b"), new ZipOptions(StripTopFolder: false)));
        Assert.Equal(["site/a", "b"], await Paths(Zip("site/a", "b")));
        Assert.Equal(["a/x", "b/y"], await Paths(Zip("a/x", "b/y")));
    }

    [Fact]
    public async Task Folders_and_what_a_system_leaves_behind_are_left_out_and_an_empty_archive_has_no_files()
    {
        Assert.Equal(["a.txt"], await Paths(Zip("site/", "site/a.txt", "__MACOSX/site/._a.txt", "site/.DS_Store", "site/img/Thumbs.db")));
        Assert.Empty(await Paths(Zip(Array.Empty<string>())));
    }

    [Fact]
    public async Task Names_of_a_western_windows_and_utf8_names_without_the_mark_are_read()
    {
        var dos = CodePagesEncodingProvider.Instance.GetEncoding(850)!;
        Assert.Equal(["Grüße.txt"], await Paths(Zip(dos, ("Grüße.txt", [1], 0))));
        // as macOS writes it: UTF-8 bytes, no mark
        var unmarked = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes("Öl.txt"));
        Assert.Equal(["Öl.txt"], await Paths(Zip(Encoding.Latin1, (unmarked, [1], 0))));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("/x")]
    [InlineData("C:\\x")]
    [InlineData("a\\..\\..\\x")]
    [InlineData("a/./x")]
    [InlineData("a//x")]
    [InlineData("a\nx")]
    public async Task A_path_that_leaves_the_folder_refuses_the_zip_with_its_name(string path)
    {
        var result = await Open(Zip("fine.txt", path));
        Assert.Equal("upload.path", result.Error!.Code);
        Assert.Equal(path.Replace('\n', '?'), result.Error.Fields!["zip_entry"]);
    }

    [Fact]
    public async Task A_link_an_encrypted_file_a_double_path_and_a_name_of_the_apps_rule_are_refused()
    {
        var link = await Open(Zip(null, ("a.txt", [1], 0), ("shortcut", "/etc/passwd"u8.ToArray(), Link)));
        Assert.Equal("zip.link", link.Error!.Code);
        Assert.Equal("shortcut", link.Error.Fields!["zip_entry"]);

        var secret = Zip("secret.txt");
        secret[Record(secret) + 8] |= 1;
        Assert.Equal("zip.encrypted", await Refused(secret));

        Assert.Equal("upload.double", await Refused(Zip("a.txt", "a.txt")));
        Assert.Equal("upload.double", await Refused(Zip("A.txt", "a.TXT")));
        Assert.Equal("upload.double", await Refused(Zip("x/a", "x/a/b", "y")));
        Assert.Equal("upload.path", await Refused(Zip("a.php"), options: new ZipOptions(Allow: p => !p.EndsWith(".php", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task The_caps_on_count_depth_one_file_and_all_files_hold()
    {
        Assert.Equal("upload.too_many", await Refused(Zip("a", "b", "c"), new UploadLimits(MaxFiles: 2)));
        Assert.Equal("upload.path", await Refused(Zip("a/b/c"), new UploadLimits(MaxDepth: 2)));
        Assert.Equal("zip.file_too_large", await Refused(Zip("abcdef"), options: new ZipOptions(MaxFileBytes: 5)));
        Assert.Equal("upload.too_large", await Refused(Zip("abc", "def"), new UploadLimits(MaxTotalBytes: 5)));
        // a list far longer than the cap allows is not even read
        Assert.Equal("upload.too_many", await Refused(Zip([.. Enumerable.Range(0, 3000).Select(i => $"folder/{i}/")]), new UploadLimits(MaxFiles: 1)));
    }

    [Fact]
    public async Task A_bomb_stops_at_the_limit_without_filling_memory()
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        using (var stream = zip.CreateEntry("zeros.bin", CompressionLevel.Optimal).Open())
        {
            var block = new byte[1024 * 1024];
            for (var i = 0; i < 200; i++) stream.Write(block);
        }
        var bomb = buffer.ToArray();
        Assert.True(bomb.Length < 1024 * 1024);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal("zip.file_too_large", await Refused(bomb));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 8 * 1024 * 1024);
        Assert.Equal("zip.ratio", await Refused(bomb, new UploadLimits(MaxTotalBytes: long.MaxValue), new ZipOptions(MaxFileBytes: long.MaxValue)));
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(1000u)]
    public async Task A_size_the_archive_claims_wrongly_refuses_it(uint claimed)
    {
        var zip = Zip("a-name-of-some-length.txt");
        BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(Record(zip) + 24), claimed);
        Assert.Equal("zip.broken", await Refused(zip));
    }

    [Fact]
    public async Task What_is_no_zip_is_refused_and_the_stream_is_closed()
    {
        Assert.Equal("zip.broken", await Refused([]));
        Assert.Equal("zip.broken", await Refused("this is not an archive, only some words"u8.ToArray()));
        Assert.Equal("zip.broken", await Refused(Zip("a.txt")[..^10]));
        var stream = new MemoryStream(new byte[100]);
        Assert.False((await ZipFiles.OpenAsync(stream, ct: TestContext.Current.CancellationToken)).Ok);
        Assert.False(stream.CanRead);
    }

    [Fact]
    public void The_zip_of_a_post_is_one_plain_zip_file_alone()
    {
        static IFormFileCollection Files(params string[] names)
        {
            var c = new FormFileCollection();
            foreach (var name in names) c.Add(new FormFile(new MemoryStream(new byte[name.Length]), 0, name.Length, "site", name));
            return c;
        }

        Assert.Equal("Site.ZIP", ZipFiles.In(Files("Site.ZIP"), "site")!.FileName);
        Assert.Equal("a.zip", ZipFiles.In(Files("", "a.zip"), "site")!.FileName);      // the other chooser, left empty
        Assert.Null(ZipFiles.In(Files("a.zip", "b.txt"), "site"));
        Assert.Null(ZipFiles.In(Files("folder/a.zip"), "site"));
        Assert.Null(ZipFiles.In(Files("a.txt"), "site"));
        Assert.Null(ZipFiles.In(Files("a.zip"), "other"));
    }

    private static string Render(IComponent c, string language = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly)[language], "tok", null, null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_drop_that_takes_a_zip_says_so_and_accepts_it_and_without_the_opt_in_nothing_changes()
    {
        var html = Render(new FileDrop("/up", "site") { Zip = true, Accept = ".css" });
        Assert.Contains("accept=\".css,.zip\"", html);
        Assert.Contains("<p class=\"drop-hint\">Or one ZIP file: it is unpacked, with its folders.</p>", html);
        Assert.Contains("Oder eine ZIP-Datei", Render(new FileDrop("/up", "site") { Zip = true }, "de"));
        Assert.DoesNotContain("accept=", Render(new FileDrop("/up", "site") { Zip = true, FilesAndFolder = true }));
        Assert.Throws<ArgumentException>(() => Render(new FileDrop("/up", "site") { Zip = true, Folder = true }));

        foreach (var off in new[] { new FileDrop("/up", "site") { Accept = ".css" }, new FileDrop("/up", "site") { FilesAndFolder = true } })
        {
            var plain = Render(off);
            Assert.DoesNotContain(".zip", plain);
            Assert.DoesNotContain("drop-hint", plain);
        }
    }
}
