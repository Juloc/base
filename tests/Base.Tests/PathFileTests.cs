using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Base.Web;
using Base.Web.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Base.Tests;

/// <summary>
/// The files an app reaches by place and path (decisions 685 to 687, FILE-07, FILE-08): the rules of a place and a path that the base checks before the app is asked (here), the share links (<c>PathFileTests.Links.cs</c>) and the thumbnails (<c>PathFileTests.Thumbs.cs</c>).
/// The app is a fake <see cref="IPathFiles"/> over a temporary folder that notes everything it is asked.
/// </summary>
public partial class PathFileTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The app of a test: <c>mine</c> is a folder of its own for each person, <c>shared</c> is everybody's, <c>rootfs</c> is a place only a root may read (never for a thumbnail or a link). A path that leaves its folder, a folder, a missing file and a file over <see cref="MaxSize"/> are null, as the seam says.
    /// </summary>
    internal sealed class FakePathFiles(string root) : IPathFiles
    {
        private readonly List<string> _asked = [];

        /// <summary>What the base asked, in order ("stat Thumb mine /a.png"); a copy, safe to read while requests run.</summary>
        public List<string> Asked { get { lock (_asked) return [.. _asked]; } }

        public List<string> Changes { get; } = [];

        public long MaxSize { get; set; } = long.MaxValue;

        public bool Throws { get; set; }

        /// <summary>What the app adds to the length of a stream it opens (an app that says one size and opens another): a test sets it.</summary>
        public long LieAboutLength { get; set; }

        /// <summary>What the app adds to the modified time of a stream it opens (a file that changed between the look and the open): a test sets it.</summary>
        public TimeSpan LieAboutModified { get; set; }

        /// <summary>While set, <see cref="OpenAsync"/> waits for it after it was noted: a test holds the renders of the thumbnails (their turns and places) as long as it wants.</summary>
        public TaskCompletionSource? Hold { get; set; }

        public string Root => root;

        public static readonly string[] Allowed = ["mine", "shared"];

        public string FolderOf(Guid person, string place) => Path.Combine(root, place == "mine" ? "mine-" + person.ToString("N") : place);

        public string FileOf(Guid person, string place, string path) => Path.Combine(FolderOf(person, place), path.TrimStart('/'));

        public void Put(Guid person, string place, string path, byte[] bytes)
        {
            var file = FileOf(person, place, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
        }

        private string? Resolve(Guid person, string place, string path, PathUse use)
        {
            if (!Allowed.Contains(place)) return null;       // "rootfs" and every other place is for neither use
            var folder = Path.GetFullPath(FolderOf(person, place));
            var full = Path.GetFullPath(Path.Combine(folder, path.TrimStart('/')));
            if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full)) return null;
            return new FileInfo(full).Length > MaxSize ? null : full;
        }

        public Task<PathEntry?> StatAsync(Guid person, string place, string path, PathUse use, CancellationToken ct)
        {
            lock (_asked) _asked.Add($"stat {use} {place} {path}");
            if (Throws) throw new InvalidOperationException("the app's own fault");
            return Task.FromResult(Resolve(person, place, path, use) is { } full ? new PathEntry(new FileInfo(full).Length, File.GetLastWriteTimeUtc(full)) : null);
        }

        public async Task<PathStream?> OpenAsync(Guid person, string place, string path, PathUse use, CancellationToken ct)
        {
            lock (_asked) _asked.Add($"open {use} {place} {path}");
            if (Throws) throw new InvalidOperationException("the app's own fault");
            if (Hold is { } hold) await hold.Task.WaitAsync(ct);
            if (Resolve(person, place, path, use) is not { } full) return null;
            var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            return new PathStream(stream, stream.Length + LieAboutLength, File.GetLastWriteTimeUtc(stream.SafeFileHandle) + LieAboutModified);
        }

        public Task LinkChangedAsync(Guid person, string place, string path, bool made, int days, CancellationToken ct)
        {
            Changes.Add($"{(made ? "made" : "ended")} {place} {path} {days}");
            return Task.CompletedTask;
        }
    }

    private static PathApp AppOver(FakePathFiles files) => new([files], NullLogger<PathApp>.Instance);

    private static string TempFolder() => Directory.CreateTempSubdirectory("base-pathfiles-").FullName;

    // ---- the rules of a place and a path (FILE-07): checked by the base before the app is asked ----

    [Fact]
    public async Task A_path_with_dot_dot_a_backslash_a_control_character_or_no_leading_slash_is_refused_before_the_app_is_asked()
    {
        var root = TempFolder();
        try
        {
            var files = new FakePathFiles(root);
            var app = AppOver(files);
            var person = Guid.NewGuid();
            files.Put(person, "mine", "/docs/a.txt", "x"u8.ToArray());
            string?[] refused =
            [
                null, "", "/", "//", "///", "docs/a.txt", "./docs/a.txt", "/../etc/passwd", "/docs/../a.txt", "/docs/..", "/docs/./a.txt", "/./a", "/docs/a.txt/..",
                "/docs\\a.txt", "\\docs\\a.txt", "/docs/a\0.txt", "/docs/a\nb.txt", "/docs/a\tb.txt", "/docs/a\u007Fb.txt", "/docs/a\u0085b.txt",
                "/docs/\u202Etxt.exe", "/docs/a\u200Bb", "/docs/a\u2028b", "/docs/a\u2029b", "/docs/\uD800x", "/docs/x\uDC00",
                "/" + new string('a', 4096),
            ];
            foreach (var path in refused)
            {
                Assert.Null(PathRules.Normalize(path));
                Assert.Null(await app.StatAsync(person, "mine", path!, PathUse.Share, Ct));
                Assert.Null(await app.OpenAsync(person, "mine", path!, PathUse.Thumb, Ct));
            }
            Assert.Empty(files.Asked);                                                      // not once was the app asked

            // what is fine is cleaned once and reaches the app exactly as cleaned
            Assert.Equal("/docs/a.txt", PathRules.Normalize("/docs/a.txt"));
            Assert.Equal("/docs/a.txt", PathRules.Normalize("//docs///a.txt/"));
            Assert.Equal("/docs/a.txt", PathRules.Normalize(PathRules.Normalize("/docs//a.txt")));
            Assert.Equal("/Ärger mit Übung/Bild 1 (2).png", PathRules.Normalize("/Ärger mit Übung/Bild 1 (2).png"));
            Assert.Equal("/ok/\U0001F600.png", PathRules.Normalize("/ok/\U0001F600.png"));           // a pair of surrogates is one character
            Assert.Equal("/a.b/..c/d..", PathRules.Normalize("/a.b/..c/d.."));                       // dots inside a name are a name
            Assert.Equal(4096, PathRules.Normalize("/" + new string('a', 4095))!.Length);
            Assert.Equal("a.txt", PathRules.NameOf("/docs/a.txt"));

            Assert.NotNull(await app.StatAsync(person, "mine", "/docs/a.txt", PathUse.Share, Ct));
            Assert.Null(await app.StatAsync(person, "mine", "//docs//a.txt", PathUse.Share, Ct));   // an unclean path is not passed on cleaned by the seam: the callers clean first
            Assert.Equal(["stat Share mine /docs/a.txt"], files.Asked);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task A_bad_place_id_is_refused_before_the_app_is_asked()
    {
        var root = TempFolder();
        try
        {
            var files = new FakePathFiles(root);
            var app = AppOver(files);
            var person = Guid.NewGuid();
            files.Put(person, "shared", "/a.txt", "x"u8.ToArray());
            foreach (var good in new[] { "a", "0", "mine", "shared", "my-files", "my_files", "a1_b2-c3", new string('a', 64) })
                Assert.Equal(good, PathRules.Place(good));
            foreach (var bad in new string?[] { null, "", " ", "Mine", "-mine", "_mine", "my files", "my.files", "my/files", "..", "a\\b", "mine\n", "mïne", new string('a', 65), "a\0", "%2e", "../etc" })
            {
                Assert.Null(PathRules.Place(bad));
                Assert.Null(await app.StatAsync(person, bad!, "/a.txt", PathUse.Share, Ct));
                Assert.Null(await app.OpenAsync(person, bad!, "/a.txt", PathUse.Thumb, Ct));
            }
            Assert.Null(await app.StatAsync(Guid.Empty, "shared", "/a.txt", PathUse.Share, Ct));          // no person, no question
            Assert.Empty(files.Asked);
            Assert.NotNull(await app.StatAsync(person, "shared", "/a.txt", PathUse.Share, Ct));
            Assert.Single(files.Asked);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task A_fault_of_the_app_is_a_not_there_and_never_reaches_the_person()
    {
        var root = TempFolder();
        try
        {
            var files = new FakePathFiles(root) { Throws = true };
            var app = AppOver(files);
            Assert.Null(await app.StatAsync(Guid.NewGuid(), "shared", "/a.txt", PathUse.Share, Ct));
            Assert.Null(await app.OpenAsync(Guid.NewGuid(), "shared", "/a.txt", PathUse.Share, Ct));
            Assert.Equal(2, files.Asked.Count);
            // cancellation is the one exception the seam lets through
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PathApp([new CancelsFiles()], NullLogger<PathApp>.Instance).StatAsync(Guid.NewGuid(), "shared", "/a.txt", PathUse.Share, cancelled.Token));
            Assert.False(new PathApp([], NullLogger<PathApp>.Instance).Has);
            Assert.Null(await new PathApp([], NullLogger<PathApp>.Instance).StatAsync(Guid.NewGuid(), "shared", "/a.txt", PathUse.Share, Ct));
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class CancelsFiles : IPathFiles
    {
        public Task<PathEntry?> StatAsync(Guid person, string place, string path, PathUse use, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult<PathEntry?>(null); }

        public Task<PathStream?> OpenAsync(Guid person, string place, string path, PathUse use, CancellationToken ct) => Task.FromResult<PathStream?>(null);
    }

    [Fact]
    public void The_addresses_of_the_part_are_fixed_and_escape_what_they_carry()
    {
        Assert.Equal("/paths/thumb?place=mine&path=%2Fa%20b%2Fc%26d.png", Base.Ui.PathFilePaths.Thumb("mine", "/a b/c&d.png"));
        Assert.Equal("/s/{token}", Base.Ui.PathFilePaths.SharePattern);
        Assert.Equal("/s/{token}/file", Base.Ui.PathFilePaths.ShareFilePattern);
        Assert.Equal("/api/path-links", Base.Ui.PathFilePaths.Links);
        Assert.Equal("/api/path-links/{id}", Base.Ui.PathFilePaths.LinkOne);
        Assert.Equal("/s/abc_-", Base.Ui.PathFilePaths.Share("abc_-"));
    }

    // ---- a running app with the fake as its IPathFiles ----

    private static byte[] Picture(int width = 800, int height = 400, string ending = ".png") => (NetVips.Image.Black(width, height) + 120).WriteToBuffer(ending);

    private static readonly byte[] Zip = [.. "PK\x03\x04"u8.ToArray(), .. Enumerable.Range(0, 300).Select(i => (byte)(i % 251))];

    private sealed class PWorld : IAsyncDisposable
    {
        public TestDb Db = null!;
        public StartAppKit Kit = null!;
        public RealPerson Ann = null!, Ben = null!;
        public string Data = "";
        public FakePathFiles Files = null!;

        public static async Task<PWorld> CreateAsync(PathFilesOptions? options = null, bool register = true, bool optionsOff = false)
        {
            var w = new PWorld { Data = Path.Combine(Path.GetTempPath(), "base-pathfiles-" + Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(w.Data);
            w.Files = new FakePathFiles(Path.Combine(w.Data, "app"));
            w.Db = await TestDb.CreateAsync(migrate: false);
            try
            {
                w.Kit = await StartAppKit.StartAsync(w.Db, options: o => o with { PathFiles = optionsOff ? null : options ?? new PathFilesOptions() }, configure: b =>
                {
                    b.Configuration["BASE_DATA"] = w.Data;
                    if (register) b.Services.AddSingleton<IPathFiles>(w.Files);
                });
            }
            catch
            {
                await w.DisposeAsync();
                throw;
            }
            w.Ann = await w.Kit.AddRealPersonAsync("ann", "member");
            w.Ben = await w.Kit.AddRealPersonAsync("ben", "member");
            return w;
        }

        public T Service<T>() where T : notnull => Kit.App.Services.GetRequiredService<T>();

        public DateTimeOffset Now => Kit.Accounts.Clock.GetUtcNow();

        public Task<HttpResponseMessage> GetAsync(string url, RealPerson? who = null, params (string, string)[] headers)
        {
            var req = Kit.Get(url, who?.Token);
            foreach (var (n, v) in headers) req.Headers.TryAddWithoutValidation(n, v);
            return Kit.Client.SendAsync(req, Ct);
        }

        /// <summary>A call of the JSON door as the app's own script makes it: the session cookie, the header <c>X-Base</c> and the own origin, a JSON body.</summary>
        public Task<HttpResponseMessage> ApiAsync(HttpMethod method, string url, RealPerson? who, object? body = null, bool origin = true, bool header = true)
        {
            var req = new HttpRequestMessage(method, url);
            if (who is not null) req.Headers.Add("Cookie", StartAppKit.Cookie + "=" + who.Token);
            if (origin) req.Headers.Add("Origin", Kit.Origin);
            if (header) req.Headers.Add("X-Base", "1");
            if (body is not null) req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            return Kit.Client.SendAsync(req, Ct);
        }

        public Task ConfirmAsync(RealPerson who) => Kit.ConfirmedAsync(who.Who);

        public async Task<(string Id, string Token, DateTimeOffset Expires)> LinkAsync(RealPerson who, string place, string path, int days = 7)
        {
            await ConfirmAsync(who);
            var r = await ApiAsync(HttpMethod.Post, PathFilePathsLinks, who, new { place, path, days });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(Ct));
            var url = doc.RootElement.GetProperty("url").GetString()!;
            Assert.StartsWith("/s/", url);
            return (doc.RootElement.GetProperty("id").GetString()!, url[3..], doc.RootElement.GetProperty("expires").GetDateTimeOffset());
        }

        public string[] CacheFiles() => Directory.Exists(Path.Combine(Data, "cache", "path-thumbs")) ? Directory.GetFiles(Path.Combine(Data, "cache", "path-thumbs")) : [];

        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(Data, true); } catch (IOException) { /* a temp folder */ }
            return new ValueTask(Task.WhenAll(Kit is null ? Task.CompletedTask : Kit.DisposeAsync().AsTask(), Db.DisposeAsync().AsTask()));
        }
    }

    private const string PathFilePathsLinks = "/api/path-links";
}
