using System.Net;
using System.Text;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Files;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Base.Tests;

/// <summary>
/// The source "Files" of the file pick (decision 887, contract <c>dateien-pick-vertrag.md</c>): which connection the app uses, the redeem of a ticket (the key, the person's sub and the limit go out; every answer of the Files app has its code; a body over the
/// limit is refused), that the bytes go through the intake like every source, and that only a page with the field frames the Files origin. The security part is first.
/// </summary>
public class FilePickFilesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Origin = "https://files.example.com";
    private const string Sandbox = "allow-scripts allow-same-origin allow-forms allow-popups allow-popups-to-escape-sandbox";
    private static readonly string Ticket = new('A', 43);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Range(0, 200).Select(i => (byte)i)];

    private static ConnectionRow Row(string origin, string kind, string[] scopes, int day) => new(Guid.NewGuid(), origin, kind, "Files", origin, scopes, null, null, new DateTimeOffset(2026, 12, day, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void The_app_uses_the_newest_connection_to_another_app_with_the_right_and_an_origin_that_may_be_framed()
    {
        var rows = new[]
        {
            Row("https://old.example.com", "app", ["files.pick"], 1),
            Row(Origin, "app", ["files.pick", "files.save"], 2),
            Row("https://hub.example.com", "hub", ["files.pick", "files.save"], 20),         // the hub is no source of files
            Row("https://odd.example.com/path", "app", ["files.pick"], 21),                   // not an origin: never a frame-src
            Row("http://files.example.com", "app", ["files.pick"], 22),                       // http only on this machine
        };
        Assert.Equal(Origin, FilePickLink.Choose(rows, FilePickLink.PickScope));
        Assert.Equal(Origin, FilePickLink.Choose(rows, FilePickLink.SaveScope));
        Assert.Null(FilePickLink.Choose(rows, "files.other"));
        Assert.Null(FilePickLink.Choose([], FilePickLink.PickScope));
    }

    private sealed class Stub(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<(HttpRequestMessage Request, string Body)> Seen = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request, body));
            return answer(request, body);
        }
    }

    private static readonly AppConnection Files = new(Origin, Origin + "/", "KEY-of-the-files-app", ["files.pick"]);

    private static HttpResponseMessage Ok(byte[] bytes, string? name = null)
    {
        var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        r.Content.Headers.ContentType = new("application/octet-stream");
        if (name is not null) r.Headers.TryAddWithoutValidation("X-File-Name", name);
        return r;
    }

    [Fact]
    public async Task The_redeem_sends_the_key_the_sub_and_the_limit_to_the_connection_and_reads_the_name_of_the_answer()
    {
        var stub = new Stub((_, _) => Ok("hello"u8.ToArray(), "UTF-8''na%C3%AFve%20file.txt"));
        using var client = new FilesClient(stub);
        var opened = await client.RedeemAsync(Files, Ticket, "sub-1", 1048576, Ct);
        Assert.True(opened.Ok, opened.Error?.Code);
        using var open = opened.Value;
        Assert.Equal("naïve file.txt", open.Name);
        Assert.Equal("hello", await new StreamReader(open.Stream).ReadToEndAsync(Ct));
        var (request, body) = Assert.Single(stub.Seen);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(Origin + "/api/files/v1/pick/redeem", request.RequestUri!.ToString());
        Assert.Equal("Bearer KEY-of-the-files-app", request.Headers.Authorization!.ToString());
        Assert.Equal("1048576", request.Headers.GetValues("X-Max-Bytes").Single());
        Assert.Equal($$"""{"ticket":"{{Ticket}}","sub":"sub-1"}""", body);          // the ticket and the sub, nothing else
    }

    [Theory]
    [InlineData(404, "pick_gone")]
    [InlineData(409, "pick_gone")]
    [InlineData(413, "pick_too_large")]
    [InlineData(401, "pick_unavailable")]
    [InlineData(403, "pick_unavailable")]
    [InlineData(500, "pick_failed")]
    [InlineData(302, "pick_failed")]          // a redirect is never followed
    public async Task Every_answer_of_the_files_app_has_its_own_code(int status, string code)
    {
        using var client = new FilesClient(new Stub((_, _) => new HttpResponseMessage((HttpStatusCode)status)));
        var opened = await client.RedeemAsync(Files, Ticket, "sub-1", 100, Ct);
        Assert.False(opened.Ok);
        Assert.Equal(code, opened.Error!.Code);
        using var down = new FilesClient(new Stub((_, _) => throw new HttpRequestException("no route")));
        Assert.Equal("pick_unavailable", (await down.RedeemAsync(Files, Ticket, "sub-1", 100, Ct)).Error!.Code);
    }

    [Fact]
    public async Task A_body_that_says_it_is_over_the_limit_is_refused_before_a_byte_is_read()
    {
        using var client = new FilesClient(new Stub((_, _) => Ok(new byte[101])));
        Assert.Equal("pick_too_large", (await client.RedeemAsync(Files, Ticket, "sub-1", 100, Ct)).Error!.Code);
    }

    /// <summary>A stream that does not know its length, so the answer is chunked and says no Content-Length.</summary>
    private sealed class Unsized(long length) : Stream
    {
        private long _left = length;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { var n = (int)Math.Min(count, _left); Array.Fill(buffer, (byte)'a', offset, n); _left -= n; return n; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Content that hands out its stream as it is (no buffering, no length), like a body on the wire.</summary>
    private sealed class Unbuffered(Stream body) : HttpContent
    {
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult(body);
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => throw new NotSupportedException();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    /// <summary>A source that is the real redeem against a stub of the Files app (the same call the base's source makes, without the connected-apps tables).</summary>
    private sealed class Redeeming(FilesClient client) : IPickSource
    {
        public string Kind => "files";
        public Task<Result<PickOpened>> OpenAsync(string id, Caller caller, long maxBytes, CancellationToken ct) => client.RedeemAsync(Files, id, "sub-1", maxBytes, ct);
    }

    private sealed class World : IAsyncDisposable
    {
        public TestDb Db = null!;
        public StartAppKit Kit = null!;
        public RealPerson Ann = null!;
        public string Data = "";

        public static async Task<World> CreateAsync(int? maxMb = null, bool linked = true)
        {
            var w = new World { Data = Path.Combine(Path.GetTempPath(), "base-pickfiles-" + Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(w.Data);
            w.Db = await TestDb.CreateAsync(migrate: false);
            w.Kit = await StartAppKit.StartAsync(w.Db, options: o => o with { FilePick = new FilePickOptions() }, configure: b => b.Configuration["BASE_DATA"] = w.Data);
            w.Ann = await w.Kit.AddRealPersonAsync("ann", "member");
            if (linked) await w.Db.ExecAsync("update users set hub_sub = 'sub-of-ann' where id = $1", w.Ann.Id);
            if (maxMb is { } m) await w.Db.ExecAsync("insert into instance_settings (key, value) values ('files.max_mb', $1::jsonb)", m.ToString());
            return w;
        }

        public string[] Stored() => Directory.Exists(Path.Combine(Data, "files")) ? Directory.GetFiles(Path.Combine(Data, "files"), "*", SearchOption.AllDirectories) : [];

        public PickedFiles PickedWith(IPickSource source, FileMedia media = FileMedia.None)
        {
            var s = Kit.App.Services;
            return new PickedFiles(s.GetRequiredService<DataSources>(), s.GetRequiredService<FileDisk>(), s.GetRequiredService<FileUploads>(), [source], NullLogger<PickedFiles>.Instance, media);
        }

        public Caller CallerOf() => new(Ann.Id, "member", "ann", "en", "auto", null, Guid.NewGuid(), Ann.Who.FormToken, false);

        /// <summary>The connection to the Files app as the connected apps keep it (the key sealed), and the link's memory refreshed.</summary>
        public async Task ConnectFilesAsync()
        {
            var s = Kit.App.Services;
            await using (var tx = await SqlTx.BeginAsync(s.GetRequiredService<DataSources>().Write, Ct))
            {
                await s.GetRequiredService<AppConnectionStore>().SaveAsync(tx, Origin, ConnectionKind.App, "Files", Origin, "KEY-of-the-files-app", ["files.pick", "files.save"], null, null, null, null, null, null, null, Ct);
                await tx.CommitAsync(Ct);
            }
            await s.GetRequiredService<FilePickLink>().RefreshAsync(Ct);
        }

        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(Data, true); } catch (IOException) { /* a temp folder */ }
            return new ValueTask(Task.WhenAll(Kit.DisposeAsync().AsTask(), Db.DisposeAsync().AsTask()));
        }
    }

    private static (HttpRequest Request, FormData Form) Post(params string[] picks)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.ContentType = "multipart/form-data; boundary=x";
        var form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["files.pick"] = picks }, new FormFileCollection());
        ctx.Request.Form = form;
        return (ctx.Request, new FormData(form));
    }

    [Fact]
    public async Task A_file_of_the_files_app_goes_through_the_intake_the_type_is_what_the_first_bytes_say_and_a_body_over_the_limit_is_cut()
    {
        await using var w = await World.CreateAsync(maxMb: 1);
        var caller = w.CallerOf();
        var (request, form) = Post("files:" + Ticket);
        // a png that the Files app calls text: the first bytes decide, the name is cleaned
        using (var client = new FilesClient(new Stub((_, _) => Ok(Png, "../x.txt"))))
        {
            var read = await w.PickedWith(new Redeeming(client)).ReadAsync(request, form, "files", caller, Ct);
            Assert.True(read.Ok, read.Error?.Code);
            var file = Assert.Single(read.Value);
            Assert.Equal(("x.txt", "image/png", (long)Png.Length), (file.Name, file.Type, file.Size));
            await file.DisposeAsync();
        }
        Assert.Empty(w.Stored());
        // no Content-Length and more than the limit: the intake stops it, nothing stays on the disk
        using (var client = new FilesClient(new Stub((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Unsized(1024 * 1024 + 5)) })))
        {
            var read = await w.PickedWith(new Redeeming(client)).ReadAsync(request, form, "files", caller, Ct);
            Assert.False(read.Ok);
            Assert.Equal("pick_too_large", read.Error!.Fields!["files"]);
        }
        Assert.Empty(w.Stored());
        // an unknown ticket is gone, said at the field
        using (var client = new FilesClient(new Stub((_, _) => new HttpResponseMessage(HttpStatusCode.NotFound))))
        {
            var read = await w.PickedWith(new Redeeming(client)).ReadAsync(request, form, "files", caller, Ct);
            Assert.Equal("pick_gone", read.Error!.Fields!["files"]);
        }
    }

    [Theory]
    [InlineData(FileMedia.None, "application/octet-stream")]
    [InlineData(FileMedia.Video, "application/octet-stream")]
    [InlineData(FileMedia.Sound, "audio/wav")]
    public async Task A_picked_sound_file_is_kept_as_what_it_is_only_in_an_app_that_declares_sound(FileMedia media, string type)
    {
        await using var w = await World.CreateAsync();
        var (request, form) = Post("files:" + Ticket);
        byte[] wav = [.. "RIFF"u8, 36, 0, 0, 0, .. "WAVEfmt "u8, .. new byte[64]];
        using var client = new FilesClient(new Stub((_, _) => Ok(wav, "song.wav")));
        var read = await w.PickedWith(new Redeeming(client), media).ReadAsync(request, form, "files", w.CallerOf(), Ct);
        Assert.True(read.Ok, read.Error?.Code);
        var file = Assert.Single(read.Value);
        Assert.Equal(type, file.Type);
        await file.DisposeAsync();
    }

    /// <summary>A body that gives a few bytes and then nothing, or a byte every moment for ever.</summary>
    private sealed class Slow(TimeSpan? every) : Stream
    {
        private bool _first = true;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (every is { } pause) await Task.Delay(pause, ct);
            else if (!_first) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            _first = false;
            buffer.Span[0] = (byte)'a';
            return 1;
        }
    }

    [Theory]
    [InlineData(false)]          // stalls after the first byte: the idle limit
    [InlineData(true)]           // a byte now and then for ever: the limit of the whole body
    public async Task A_redeem_that_stalls_or_never_ends_is_a_field_error_and_leaves_no_half_file(bool drips)
    {
        await using var w = await World.CreateAsync();
        var (request, form) = Post("files:" + Ticket);
        using var client = new FilesClient(new Stub((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new Unbuffered(new Slow(drips ? TimeSpan.FromMilliseconds(20) : null)) }))
        {
            IdleLimit = drips ? TimeSpan.FromSeconds(20) : TimeSpan.FromMilliseconds(200),
            BodyLimit = drips ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromSeconds(60),
        };
        var read = await w.PickedWith(new Redeeming(client)).ReadAsync(request, form, "files", w.CallerOf(), Ct);
        Assert.False(read.Ok);
        Assert.Equal("pick_unavailable", read.Error!.Fields!["files"]);
        Assert.Empty(w.Stored());
    }

    [Fact]
    public async Task A_person_without_a_hub_subject_is_offered_this_device_only_and_a_ticket_is_never_sent()
    {
        await using var w = await World.CreateAsync(linked: false);
        await w.ConnectFilesAsync();
        var dialog = await (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-attach", w.Ann.Token), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("<b-pickdlg", dialog);
        Assert.DoesNotContain("name=\"pick-src\"", dialog);
        Assert.DoesNotContain("<iframe", dialog);
        // a ticket posted anyway: the real source stops before the Files app is called
        var (request, form) = Post("files:" + Ticket);
        var read = await w.Kit.App.Services.GetRequiredService<PickedFiles>().ReadAsync(request, form, "files", w.CallerOf(), Ct);
        Assert.Equal("pick_unavailable", read.Error!.Fields!["files"]);
    }

    [Fact]
    public async Task Only_a_page_with_the_field_frames_the_files_origin_and_the_dialog_offers_the_source_only_with_a_connection()
    {
        await using var w = await World.CreateAsync();
        // no connection to the Files app: no source, no frame
        var dialog = await (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-attach", w.Ann.Token), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("value=\"files\"", dialog);
        Assert.DoesNotContain("value=\"drive\"", dialog);
        Assert.DoesNotContain("source=drive", dialog);
        Assert.DoesNotContain("<iframe", dialog);
        var none = await w.Kit.Client.SendAsync(w.Kit.Get("/base/catalog?only=file-pick", w.Ann.Token), Ct);
        Assert.DoesNotContain(Origin, FrameSrc(none));          // (the catalogue's own preview frames this origin: 'self')

        await w.ConnectFilesAsync();
        var framed = await w.Kit.Client.SendAsync(w.Kit.Get("/base/catalog?only=file-pick", w.Ann.Token), Ct);
        Assert.Equal("frame-src 'self' " + Origin, FrameSrc(framed));          // the origin of the Files app and nothing else beside it
        // pages without the field have no frame of the Files app
        Assert.DoesNotContain(Origin, FrameSrc(await w.Kit.Client.SendAsync(w.Kit.Get("/base/catalog?only=card", w.Ann.Token), Ct)));
        foreach (var other in new[] { "/", "/files" })
            Assert.Equal("", FrameSrc(await w.Kit.Client.SendAsync(w.Kit.Get(other, w.Ann.Token), Ct)));
        // the dialog now offers the source and carries the address of the Files page; its own answer frames nothing
        var response = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-attach&multiple=1&accept=image%2F*", w.Ann.Token), Ct);
        dialog = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("value=\"files\"", dialog);
        Assert.Contains("data-origin=\"" + Origin + "\"", dialog);
        Assert.Contains("data-src=\"" + Origin + "/pick?app=", dialog);
        Assert.Contains("&amp;multiple=1&amp;accept=image%2F%2A\"", dialog);
        Assert.Contains("value=\"drive\"", dialog);         // Google Drive comes with the Files connection: the same page, asked for the Drive
        Assert.Contains("&amp;accept=image%2F%2A&amp;source=drive\"", dialog);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(dialog, "<iframe").Count);
        Assert.DoesNotContain("<iframe src", dialog);        // the script gives a frame its address when its source is first chosen
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(dialog, "<iframe[^>]* sandbox=\"" + Sandbox + "\"").Count);
        Assert.Equal("", FrameSrc(response));          // the dialog card itself frames nothing: the frame lives on the page that opens it
    }

    /// <summary>The frame-src of an answer's policy, whole ("" when it has none).</summary>
    private static string FrameSrc(HttpResponseMessage response) =>
        System.Text.RegularExpressions.Regex.Match(string.Join(';', response.Headers.GetValues("Content-Security-Policy")), "frame-src[^;]*").Value;
}
