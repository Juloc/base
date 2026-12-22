using System.Net;
using System.Text;
using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// "Save in Files" (decision 888, contract <c>dateien-pick-vertrag.md</c>): the menu line only with a connection that holds <c>files.save</c>, and the door <c>POST /base/files/save</c>: it needs the session, the own origin and the session's token before
/// anybody is asked, it asks the app's hook with the caller, and it puts the bytes into the slot with the connect key. The security part is first.
/// </summary>
public class FilePickSaveTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Origin = "https://files.example.com";
    private static readonly string Slot = "Sl0t" + new string('x', 39);

    private sealed class Hook : IFileSaveSource
    {
        public readonly List<(Guid Person, string Ref)> Asked = [];
        public byte[]? Bytes = "%PDF-1.7 the bytes of the file"u8.ToArray();

        public Task<FileToSave?> OpenAsync(Caller caller, string fileRef, CancellationToken ct)
        {
            Asked.Add((caller.UserId, fileRef));
            return Task.FromResult<FileToSave?>(Bytes is null ? null : new FileToSave(new MemoryStream(Bytes), Bytes.Length));
        }

        public readonly List<(Guid Person, string Ref)> Described = [];
        public FileSaveName? Name = new("../../a b.pdf", 312);

        public Task<FileSaveName?> DescribeAsync(Caller caller, string fileRef, CancellationToken ct)
        {
            Described.Add((caller.UserId, fileRef));
            return Task.FromResult(Name);
        }
    }

    private sealed class Files(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<(HttpRequestMessage Request, byte[] Body)> Seen = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add((request, request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct)));
            return answer(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class World : IAsyncDisposable
    {
        public TestDb Db = null!;
        public StartAppKit Kit = null!;
        public RealPerson Ann = null!;
        public string Data = "";
        public readonly Hook Hook = new();
        public Files Stub = null!;

        public static async Task<World> CreateAsync(Func<HttpRequestMessage, HttpResponseMessage>? answer = null, bool hook = true, bool linked = true)
        {
            var w = new World { Data = Path.Combine(Path.GetTempPath(), "base-picksave-" + Guid.NewGuid().ToString("N")) };
            w.Stub = new Files(answer ?? (_ => Json(HttpStatusCode.OK, $$"""{"place":"mine","path":"/From the app/a.pdf","name":"a (2).pdf","link":"{{Origin}}/f/abc"}""")));
            Directory.CreateDirectory(w.Data);
            w.Db = await TestDb.CreateAsync(migrate: false);
            w.Kit = await StartAppKit.StartAsync(w.Db, options: o => o with { FilePick = new FilePickOptions() }, configure: b =>
            {
                b.Configuration["BASE_DATA"] = w.Data;
                b.Services.AddSingleton(new FilesClient(w.Stub));
                if (hook) b.Services.AddSingleton<IFileSaveSource>(w.Hook);
            });
            w.Ann = await w.Kit.AddRealPersonAsync("ann", "member");
            if (linked) await w.Db.ExecAsync("update users set hub_sub = 'sub-of-ann' where id = $1", w.Ann.Id);
            return w;
        }

        public async Task ConnectAsync(params string[] scopes)
        {
            var s = Kit.App.Services;
            await using (var tx = await SqlTx.BeginAsync(s.GetRequiredService<DataSources>().Write, Ct))
            {
                await s.GetRequiredService<AppConnectionStore>().SaveAsync(tx, Origin, ConnectionKind.App, "Files", Origin, "KEY-of-the-files-app", scopes, null, null, null, null, null, null, null, Ct);
                await tx.CommitAsync(Ct);
            }
            await s.GetRequiredService<FilePickLink>().RefreshAsync(Ct);
        }

        public Task<HttpResponseMessage> PostAsync(TestPerson? who, string? token, string slot, string fileRef = "doc-7", string? origin = "default") =>
            Kit.Client.SendAsync(Kit.Post(FilePick.SavePath, who, token, [new("ref", fileRef), new("slot", slot)], origin), Ct);

        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(Data, true); } catch (IOException) { /* a temp folder */ }
            return new ValueTask(Task.WhenAll(Kit.DisposeAsync().AsTask(), Db.DisposeAsync().AsTask()));
        }
    }

    [Fact]
    public async Task The_door_needs_the_session_the_own_origin_and_the_token_and_nobody_is_asked_before()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectAsync("files.pick", "files.save");
        var anonymous = await w.PostAsync(null, w.Ann.Who.FormToken, Slot);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var noToken = await w.PostAsync(w.Ann.Who, null, Slot);
        Assert.Equal(HttpStatusCode.Forbidden, noToken.StatusCode);
        var wrongToken = await w.PostAsync(w.Ann.Who, "not-the-token", Slot);
        Assert.Equal(HttpStatusCode.Forbidden, wrongToken.StatusCode);
        var otherOrigin = await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot, origin: "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, otherOrigin.StatusCode);
        var noOrigin = await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot, origin: null);
        Assert.Equal(HttpStatusCode.Forbidden, noOrigin.StatusCode);
        Assert.Empty(w.Hook.Asked);          // the app's hook was never asked
        Assert.Empty(w.Stub.Seen);           // and the Files app was never called
        // the door is a POST of the own form: a GET finds nothing
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await w.Kit.Client.SendAsync(w.Kit.Get(FilePick.SavePath, w.Ann.Token), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_save_asks_the_hook_with_the_caller_and_puts_the_bytes_into_the_slot_with_the_key()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectAsync("files.pick", "files.save");
        var response = await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot, "doc-7");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((w.Ann.Id, "doc-7"), Assert.Single(w.Hook.Asked));
        var (put, body) = Assert.Single(w.Stub.Seen);
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal($"{Origin}/api/files/v1/save/{Slot}", put.RequestUri!.ToString());
        Assert.Equal("Bearer KEY-of-the-files-app", put.Headers.Authorization!.ToString());
        Assert.Equal("sub-of-ann", put.Headers.GetValues("X-Hub-Subject").Single());
        Assert.Equal(w.Hook.Bytes, body);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.True(answer.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("a (2).pdf", answer.RootElement.GetProperty("name").GetString());
        Assert.Equal(Origin + "/f/abc", answer.RootElement.GetProperty("link").GetString());
    }

    [Fact]
    public async Task A_link_of_another_origin_is_never_handed_to_the_page_and_a_wrong_slot_or_a_missing_file_asks_nobody()
    {
        await using var w = await World.CreateAsync(_ => Json(HttpStatusCode.OK, """{"name":"a.pdf","link":"https://evil.example/f/abc"}"""));
        await w.ConnectAsync("files.save");
        using var answer = JsonDocument.Parse(await (await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot)).Content.ReadAsStringAsync(Ct));
        Assert.Equal(JsonValueKind.Null, answer.RootElement.GetProperty("link").ValueKind);
        Assert.Single(w.Stub.Seen);
        // not the shape of a slot, or no reference: refused before the app is asked
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, "short")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot + "!")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot, "")).StatusCode);
        Assert.Single(w.Hook.Asked);
        // the app has no such file for the person: gone, and nothing is sent
        w.Hook.Bytes = null;
        Assert.Equal(HttpStatusCode.NotFound, (await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot, "doc-9")).StatusCode);
        Assert.Single(w.Stub.Seen);
    }

    /// <summary>An answer that never ends: whatever is read of it is counted.</summary>
    private sealed class Endless : HttpContent
    {
        public long Read;

        private sealed class Bytes(Endless owner) : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) { Array.Fill(buffer, (byte)' ', offset, count); owner.Read += count; return count; }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Bytes(this));
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => throw new NotSupportedException("the answer must not be buffered");
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    [Fact]
    public async Task An_endless_or_too_long_answer_to_a_save_is_read_to_the_limit_and_no_further()
    {
        var connection = new AppConnection(Origin, Origin, "KEY-of-the-files-app", ["files.save"]);
        var endless = new Endless();
        var said = new HttpResponseMessage(HttpStatusCode.OK) { Content = endless };
        using var client = new FilesClient(new Files(_ => said));
        var saved = await client.SaveAsync(connection, Slot, "sub-1", new MemoryStream([1]), 1, Ct);
        Assert.Equal("pick_failed", saved.Error!.Code);
        Assert.Equal(FilesClient.MaxSaveAnswer + 1, endless.Read);
        // one byte over the limit, and a good answer of exactly the limit
        static string Answer(int length) => """{"name":"a.pdf"}""".PadRight(length);
        using var over = new FilesClient(new Files(_ => Json(HttpStatusCode.OK, Answer(FilesClient.MaxSaveAnswer + 1))));
        Assert.Equal("pick_failed", (await over.SaveAsync(connection, Slot, "sub-1", new MemoryStream([1]), 1, Ct)).Error!.Code);
        using var full = new FilesClient(new Files(_ => Json(HttpStatusCode.OK, Answer(FilesClient.MaxSaveAnswer))));
        Assert.Equal("a.pdf", (await full.SaveAsync(connection, Slot, "sub-1", new MemoryStream([1]), 1, Ct)).Value.Name);
    }

    [Theory]
    [InlineData(409, 409, "gone")]
    [InlineData(404, 409, "gone")]
    [InlineData(413, 413, "too_large")]
    [InlineData(403, 502, "unavailable")]
    [InlineData(500, 502, "failed")]
    public async Task Every_answer_of_the_files_app_has_its_status_and_code(int theirs, int ours, string code)
    {
        await using var w = await World.CreateAsync(_ => new HttpResponseMessage((HttpStatusCode)theirs));
        await w.ConnectAsync("files.save");
        var response = await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot);
        Assert.Equal((HttpStatusCode)ours, response.StatusCode);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(code, answer.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Without_a_connection_with_the_right_or_without_a_hook_there_is_no_line_and_no_save()
    {
        await using var none = await World.CreateAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await none.PostAsync(none.Ann.Who, none.Ann.Who.FormToken, Slot)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await none.Kit.Client.SendAsync(none.Kit.Get("/base/pick/save?ref=doc-7&name=a.pdf&size=12", none.Ann.Token), Ct)).StatusCode);
        await none.ConnectAsync("files.pick");          // the right to pick is not the right to save
        Assert.Equal(HttpStatusCode.NotFound, (await none.PostAsync(none.Ann.Who, none.Ann.Who.FormToken, Slot)).StatusCode);
        Assert.Empty(none.Hook.Asked);
        await using var noHook = await World.CreateAsync(hook: false);
        await noHook.ConnectAsync("files.save");
        Assert.Equal(HttpStatusCode.NotFound, (await noHook.PostAsync(noHook.Ann.Who, noHook.Ann.Who.FormToken, Slot)).StatusCode);
        Assert.Null(noHook.Kit.App.Services.GetRequiredService<IFilePickView>().SaveOrigin);
    }

    [Fact]
    public async Task A_person_without_a_hub_subject_is_stopped_before_the_hook_and_the_dialog_has_no_frame()
    {
        await using var w = await World.CreateAsync(linked: false);
        await w.ConnectAsync("files.pick", "files.save");
        var response = await w.PostAsync(w.Ann.Who, w.Ann.Who.FormToken, Slot);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(w.Hook.Asked);
        Assert.Empty(w.Stub.Seen);
        var html = await (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/save?ref=doc-7&name=a.pdf&size=1", w.Ann.Token), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("JulOS", html);
        Assert.DoesNotContain("<iframe", html);
        Assert.DoesNotContain("<b-picksave", html);
    }

    private sealed class Offering(string? origin) : IFilePickView
    {
        public bool Enabled => true;
        public string? PickOrigin => null;
        public string? SaveOrigin => origin;
        public string AppId => "mail";
    }

    private static string Menu(IFilePickView? view)
    {
        var texts = HtmlWriterTests.Texts(("m", "Actions"), ("x", "Open"), ("pick.save_line", "Save in Files"));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, texts, uses: new PageUses { FilePick = view });
        new Menu("m", MenuItem.Link("x", "/open"), FilePick.SaveLine("doc-7"), MenuItem.Link("x", "/open2")).Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_menu_line_is_written_only_where_the_app_may_save_in_files()
    {
        var with = Menu(new Offering(Origin));
        Assert.Contains("data-dialog", with);          // the dialog host opens it
        Assert.Contains("href=\"/base/pick/save?ref=doc-7\"", with);
        Assert.Contains("Save in Files", with);
        foreach (var without in new[] { Menu(null), Menu(new Offering(null)) })
        {
            Assert.DoesNotContain("pick/save", without);
            Assert.DoesNotContain("Save in Files", without);
            Assert.Contains("/open2", without);          // the other lines stay
        }
        Assert.Throws<ArgumentException>(() => FilePick.SaveLine(""));
        Assert.Throws<ArgumentException>(() => FilePick.SaveLine("a\nb"));
    }

    [Fact]
    public async Task The_save_dialog_asks_the_hook_for_the_name_and_writes_it_into_no_address()
    {
        await using var w = await World.CreateAsync();
        await w.ConnectAsync("files.pick", "files.save");
        var response = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/save?ref=doc-7&name=evil.pdf&size=9&from=evil", w.Ann.Token), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("<b-picksave", html);
        Assert.Matches("<iframe[^>]* sandbox=\"allow-scripts allow-same-origin allow-forms allow-popups allow-popups-to-escape-sandbox\"", html);
        Assert.Contains("data-src=\"" + Origin + "/save?app=", html);
        Assert.Equal((w.Ann.Id, "doc-7"), Assert.Single(w.Hook.Described));
        Assert.Contains("data-name=\"a b.pdf\"", html);                              // the hook's name, cleaned, as data of the element
        Assert.Contains("&amp;size=312&amp;from=", html);                              // the hook's size
        foreach (var no in new[] { "name=a", "a%20b", "evil" }) Assert.DoesNotContain(no, html);          // no name in an address, and no value of the request
        Assert.Contains("data-token=\"" + w.Ann.Who.FormToken + "\"", html);
        Assert.DoesNotContain("frame-src", string.Join(';', response.Headers.GetValues("Content-Security-Policy")));
        // the page that HAS the menu line frames the Files origin, and the others do not (decision 887)
        var scriptless = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/save?ref=&name=a.pdf&size=1", w.Ann.Token), Ct);
        Assert.Equal(HttpStatusCode.NotFound, scriptless.StatusCode);
        // a file the hook does not give this person is not there
        w.Hook.Name = null;
        Assert.Equal(HttpStatusCode.NotFound, (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/save?ref=doc-9", w.Ann.Token), Ct)).StatusCode);
    }
}
