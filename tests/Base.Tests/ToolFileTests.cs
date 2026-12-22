using System.Net;
using System.Text;
using System.Text.Json;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;
using StartApp;

namespace Base.Tests;

/// <summary>
/// A file through the tool door: one file of up to 10 MB as the argument of a marked tool (<see cref="ToolFile"/>) and a file as the answer of a tool (<see cref="ToolFileAnswer"/>, sent as MCP image content or as an embedded resource with a blob).
/// Throwaway bytes only; the services are made for the tests and read-only, so no approval stands in the way.
/// </summary>
public class ToolFileTests
{
    private const int MB = 1024 * 1024;

    // ---- the tools of the tests ----

    public sealed record TakeIn(ToolFile Photo, string? Note = null);
    public sealed record Seen(int Size);
    public sealed record NoteIn(string Text);
    public sealed record Want(string Kind);
    public sealed record TwoFiles(ToolFile A, ToolFile B);

    private static byte[]? _received;
    private static string? _receivedName;
    private static Base.Data.DataSources? _sources;

    [Tool(Main = true)]
    private sealed class TakeFile : Service<TakeIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<Seen>> Run(Call<TakeIn> c) { _received = c.In.Photo.Data; _receivedName = c.In.Photo.Name; return ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Photo.Data.Length)); }
    }

    [Tool(Main = true)]
    private sealed class NoteOnly : Service<NoteIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<Seen>> Run(Call<NoteIn> c) => ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Text.Length));
    }

    internal static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];
    internal static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% made-up\n");

    [Tool(Main = true)]
    private sealed class GiveFile : Service<Want, ToolFileAnswer>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<ToolFileAnswer>> Run(Call<Want> c) => ValueTask.FromResult<Result<ToolFileAnswer>>(c.In.Kind switch
        {
            "png" => new ToolFileAnswer("holiday notes.txt", Png),                       // the name says text, the bytes say png: the bytes win
            "pdf" => new ToolFileAnswer("scan one.pdf", Pdf),
            "big" => new ToolFileAnswer("big.bin", new byte[10 * MB + 1]),
            "zip" => new ToolFileAnswer("a.zip", [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4]),
            "text" => new ToolFileAnswer("a.txt", Encoding.ASCII.GetBytes("password: hunter2 (made up)\n")),
            _ => Error.NotFound(),
        });
    }

    // an Execute service that calls "another server" and changes nothing: the door treats it as a read (ReadsOnly)
    [Tool(Main = true)]
    private sealed class RemoteCheck : Service<NoteIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true };
        protected override ValueTask<Result<Seen>> Run(Call<NoteIn> c) => ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Text.Length));
    }

    [Tool(Main = true)]
    private sealed class RemoteFile : Service<Want, ToolFileAnswer>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true, Danger = Danger.None };
        protected override ValueTask<Result<ToolFileAnswer>> Run(Call<Want> c) => ValueTask.FromResult<Result<ToolFileAnswer>>(new ToolFileAnswer("remote.png", Png));
    }

    // a change that takes a file (Belege's add_receipt_photo): through the hub it runs only when the person approved exactly this file
    [Tool(Main = true)]
    private sealed class AddPhoto : Service<TakeIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Write, "items.write") { Preview = typeof(PreviewPhoto) };
        protected override ValueTask<Result<Seen>> Run(Call<TakeIn> c) { Interlocked.Increment(ref _added); _receivedName = c.In.Photo.Name; return ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Photo.Data.Length)); }
    }

    private static int _added;

    [NoTool("the preview of add_photo")]
    private sealed class PreviewPhoto : Service<TakeIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<Seen>> Run(Call<TakeIn> c) => ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Photo.Data.Length));
    }

    // a ReadsOnly service that tells a write, one that writes, and one that writes only its own history line inside the audit scope
    [Tool(Main = true)]
    private sealed class RemoteTells : Service<NoteIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true };
        protected override ValueTask<Result<Seen>> Run(Call<NoteIn> c) { c.Wrote(); return ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    }

    [Tool(Main = true)]
    private sealed class RemoteWrites : Service<NoteIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true };
        protected override async ValueTask<Result<Seen>> Run(Call<NoteIn> c)
        {
            if (c.In.Text == "row") await _sources!.Write.ExecAsync("insert into sk_items (id, user_id, title) values (gen_random_uuid(), $1, 'x')", c.Ct, c.UserId);
            else if (c.In.Text == "swallow") { try { await _sources!.Write.ExecAsync("delete from sk_items", c.Ct); } catch (ReadsOnlyWriteException) { } }
            else if (c.In.Text == "audit") { using (RequestDb.Audit()) await _sources!.Write.ExecAsync("delete from sk_items where false", c.Ct); }
            else await _sources!.Write.ExecAsync("delete from sk_items where false", c.Ct);
            return new Seen(1);
        }
    }

    private sealed class ReadsOnlyRead : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Read, "items.read") { ReadsOnly = true }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyWrite : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Write, "items.write") { ReadsOnly = true }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyRoutine : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true, Danger = Danger.Routine }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyUndo : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true, Undo = typeof(TakeFile) }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }

    [Tool] private sealed class TwoFilesTool : Service<TwoFiles, None> { public override ServiceInfo Info => new(Op.Read, "items.read"); protected override ValueTask<Result<None>> Run(Call<TwoFiles> c) => ValueTask.FromResult<Result<None>>(new None()); }
    [Tool] private sealed class WriteGivesFile : Service<Want, ToolFileAnswer> { public override ServiceInfo Info => new(Op.Write, "items.write"); protected override ValueTask<Result<ToolFileAnswer>> Run(Call<Want> c) => ValueTask.FromResult<Result<ToolFileAnswer>>(Error.NotFound()); }

    private static Task<StartAppKit> StartWithFileToolsAsync(TestDb db, Func<BaseAppOptions, BaseAppOptions>? options = null) =>
        StartAppKit.StartAsync(db, options: options, configure: WithFileTools);

    /// <summary>The tools of these tests, all of them (each has a line in Texts/tools.en.txt), and the texts of the one that writes: the page "AI tools" needs them (TOOL-03), so they go in after the app registered its own catalog.</summary>
    private static void WithFileTools(Microsoft.AspNetCore.Builder.WebApplicationBuilder b)
    {
        foreach (var service in new IService[] { new TakeFile(), new NoteOnly(), new GiveFile(), new RemoteCheck(), new RemoteFile(), new RemoteTells(), new RemoteWrites(), new AddPhoto(), new PreviewPhoto() }) b.Services.AddSingleton(service);
        b.Host.ConfigureContainer<IServiceCollection>((_, services) => services.AddSingleton(new Base.Ui.TextCatalog(Base.Ui.Texts.Load(["de", "en"], TextAssemblies))));
    }

    private static readonly System.Reflection.Assembly[] TextAssemblies = [typeof(Base.Ui.Page).Assembly, typeof(BaseApp).Assembly, typeof(StartApp.StartAppHost).Assembly, typeof(ToolFileTests).Assembly];

    private static async Task<(StartAppKit Kit, string Token, TestPerson Person)> SignedAsync(TestDb db, Func<BaseAppOptions, BaseAppOptions>? options = null, bool fileTools = true)
    {
        var kit = fileTools ? await StartWithFileToolsAsync(db, options) : await StartAppKit.StartAsync(db, options: options);
        var mia = await kit.AddPersonAsync("mia", "member");
        var (token, _) = await ToolDoorTests.TokenAsync(db, mia.Id);
        return (kit, token, mia);
    }

    /// <summary>A call of a tool: the whole result (the content items are not all text).</summary>
    private static async Task<(ToolDoorTests.Reply Reply, bool IsError, JsonElement[] Content)> CallAsync(StartAppKit kit, string token, string tool, object arguments)
    {
        var reply = await ToolDoorTests.AsAsync(kit, token, "tools/call", new { name = tool, arguments });
        Assert.Equal(HttpStatusCode.OK, reply.Status);
        return (reply, reply.Result.GetProperty("isError").GetBoolean(), [.. reply.Result.GetProperty("content").EnumerateArray()]);
    }

    private static object FileArgument(byte[] data, string name = "photo.png") => new { photo = new { name, data = Convert.ToBase64String(data) } };

    private static byte[] Random(int size)
    {
        var bytes = new byte[size];
        new System.Random(7).NextBytes(bytes);
        return bytes;
    }

    // ---- the file as an argument ----

    [Fact]
    public async Task A_file_tool_takes_a_file_of_nine_megabytes_with_its_exact_bytes_and_refuses_one_byte_more_eleven_and_an_empty_one()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;

        var nine = Random(9 * MB);
        var (reply, isError, content) = await CallAsync(kit, token, "take_file", FileArgument(nine));
        Assert.False(isError);
        Assert.Equal(nine.Length, ToolDoorTests.Parse(content[0].GetProperty("text").GetString()!)["size"]!.GetValue<int>());
        Assert.True(nine.AsSpan().SequenceEqual(_received));                                                        // the service got the exact bytes

        _received = null;
        var (_, tooBig, bigContent) = await CallAsync(kit, token, "take_file", FileArgument(new byte[10 * MB + 1]));        // one byte over
        Assert.True(tooBig);
        var answer = ToolDoorTests.Parse(bigContent[0].GetProperty("text").GetString()!);
        Assert.Equal("invalid_arguments", answer["error"]!.GetValue<string>());
        Assert.Equal("too_large", answer["fields"]!["photo"]!.GetValue<string>());
        Assert.Null(_received);                                                                                      // nothing ran

        var (_, empty, emptyContent) = await CallAsync(kit, token, "take_file", FileArgument([]));
        Assert.True(empty);
        Assert.Equal("required", ToolDoorTests.Parse(emptyContent[0].GetProperty("text").GetString()!)["fields"]!["photo"]!.GetValue<string>());

        // 11 MB is more than the stream limit (the usual 64 KiB, the file in base 64 and 8 KiB, about 10.5 MB of file): refused as a request before it is read
        var huge = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("tools/call", new { name = "take_file", arguments = FileArgument(new byte[11 * MB]) }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, huge.Status);
        Assert.Equal("request_too_large", huge.ErrorCode);
    }

    [Fact]
    public async Task A_call_of_a_tool_without_a_file_is_still_held_to_the_usual_limit_when_the_app_has_a_file_tool()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;
        var pad = new string('x', 100 * 1024);          // over the 64 KiB of a body, under the room of a file

        var note = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("tools/call", new { name = "note_only", arguments = new { text = pad } }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, note.Status);
        Assert.Equal("request_too_large", note.ErrorCode);

        var ping = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("ping", new { pad }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, ping.Status);

        var notification = await ToolDoorTests.SendAsync(kit, """{"jsonrpc":"2.0","method":"notifications/initialized","params":{"pad":"%s"}}""".Replace("%s", pad), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, notification.Status);

        var small = await CallAsync(kit, token, "note_only", new { text = "short" });                                  // and a normal call is as before
        Assert.False(small.IsError);

        var file = await CallAsync(kit, token, "take_file", FileArgument(Random(200 * 1024)));                         // the call of the file tool of the same size is fine
        Assert.False(file.IsError);
    }

    [Fact]
    public async Task An_app_without_a_file_tool_keeps_the_old_limit()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db, fileTools: false);
        await using var disposeKit = kit;
        var big = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("ping", new { pad = new string('x', 100 * 1024) }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, big.Status);
        Assert.Equal("request_too_large", big.ErrorCode);
        var ok = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("ping", new { pad = new string('x', 10 * 1024) }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal(64 * 1024, new ToolDoorOptions().MaxBodyBytes);
        Assert.Equal(10 * MB, new ToolDoorOptions().MaxFileBytes);
        Assert.Throws<InvalidOperationException>(() => new ToolDoorOptions(MaxFileBytes: 100).Check());
        Assert.Throws<InvalidOperationException>(() => new ToolDoorOptions(MaxFileBytes: 26 * MB).Check());
    }

    [Fact]
    public void Two_files_in_one_input_stop_the_start_and_the_schema_of_a_file_names_its_name_and_its_bytes_in_base_64()
    {
        const string texts = "two_files_tool = Takes two.\ntake_file = One.\nwrite_gives_file = Gives.\n";
        var two = Assert.Throws<InvalidOperationException>(() => ToolCatalog.Build([new TwoFilesTool()], _ => new StringReader(texts)));
        Assert.Contains("more than one ToolFile", two.Message);
        var write = Assert.Throws<InvalidOperationException>(() => ToolCatalog.Build([new WriteGivesFile()], _ => new StringReader(texts)));
        Assert.Contains("not a read", write.Message);

        var catalog = ToolCatalog.Build([new TakeFile()], _ => new StringReader("take_file = One.\n"));
        Assert.True(catalog.HasFileTool);
        Assert.True(catalog.ByName["take_file"].TakesFile);
        var photo = ToolShape.Of(typeof(TakeIn)).Schema["properties"]!["photo"]!;
        Assert.Equal("object", photo["type"]!.GetValue<string>());
        Assert.Equal("string", photo["properties"]!["name"]!["type"]!.GetValue<string>());
        Assert.Equal("string", photo["properties"]!["data"]!["type"]!.GetValue<string>());
        Assert.Equal("base64", photo["properties"]!["data"]!["contentEncoding"]!.GetValue<string>());
        Assert.Equal("the file's bytes in base64, at most 10 MB", photo["properties"]!["data"]!["description"]!.GetValue<string>());
        Assert.Equal(["name", "data"], photo["required"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(["photo"], ToolShape.Of(typeof(TakeIn)).Schema["required"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Contains("at most 2.5 MB", ToolShape.Of(typeof(TakeIn), 2_621_440).Schema["properties"]!["photo"]!["properties"]!["data"]!["description"]!.GetValue<string>());
        Assert.False(ToolCatalog.Build([new NoteOnly()], _ => new StringReader("note_only = Note.\n")).HasFileTool);
    }

    [Fact]
    public async Task The_list_shows_the_schema_of_a_file_argument()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;
        var list = await ToolDoorTests.AsAsync(kit, token, "tools/list");
        var tool = list.Result.GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "take_file");
        var photo = tool.GetProperty("inputSchema").GetProperty("properties").GetProperty("photo");
        Assert.Equal("base64", photo.GetProperty("properties").GetProperty("data").GetProperty("contentEncoding").GetString());
        Assert.StartsWith("The picture to take.", photo.GetProperty("description").GetString());
    }

    // ---- the file as an answer ----

    [Fact]
    public async Task A_png_answer_comes_as_image_content_by_its_bytes_and_a_pdf_as_a_resource_with_a_blob()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;

        var (_, isError, png) = await CallAsync(kit, token, "give_file", new { kind = "png" });
        Assert.False(isError);
        Assert.Equal(2, png.Length);
        var told = ToolDoorTests.Parse(png[0].GetProperty("text").GetString()!);
        Assert.Equal("holiday notes.txt", told["name"]!.GetValue<string>());
        Assert.Equal("image/png", told["type"]!.GetValue<string>());                                             // sniffed, though the name says .txt
        Assert.Equal(Png.Length, told["size"]!.GetValue<int>());
        Assert.DoesNotContain(Convert.ToBase64String(Png), png[0].GetProperty("text").GetString());             // the bytes are not in the text
        Assert.Equal("image", png[1].GetProperty("type").GetString());
        Assert.Equal("image/png", png[1].GetProperty("mimeType").GetString());
        Assert.Equal(Png, Convert.FromBase64String(png[1].GetProperty("data").GetString()!));

        var (_, pdfError, pdf) = await CallAsync(kit, token, "give_file", new { kind = "pdf" });
        Assert.False(pdfError);
        Assert.Equal("application/pdf", ToolDoorTests.Parse(pdf[0].GetProperty("text").GetString()!)["type"]!.GetValue<string>());
        Assert.Equal("resource", pdf[1].GetProperty("type").GetString());
        var resource = pdf[1].GetProperty("resource");
        Assert.Equal("file:///scan%20one.pdf", resource.GetProperty("uri").GetString());
        Assert.Equal("application/pdf", resource.GetProperty("mimeType").GetString());
        Assert.Equal(Pdf, Convert.FromBase64String(resource.GetProperty("blob").GetString()!));

        // anything else is refused, so a text or an archive never goes around the filter of the text answer
        foreach (var kind in new[] { "text", "zip" })
        {
            var (_, notAllowed, refused) = await CallAsync(kit, token, "give_file", new { kind });
            Assert.True(notAllowed);
            Assert.Single(refused);
            Assert.Equal("file_type_not_allowed", ToolDoorTests.Parse(refused[0].GetProperty("text").GetString()!)["error"]!.GetValue<string>());
            Assert.DoesNotContain("hunter2", refused[0].GetProperty("text").GetString());
        }
    }

    [Fact]
    public async Task The_name_of_a_file_is_cleaned_before_the_service_gets_it_and_a_name_that_is_nothing_is_required()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;

        var (_, ok, _) = await CallAsync(kit, token, "take_file", FileArgument(Random(100), "../..\\etc/pa\r\nss\u202Ewd.png"));
        Assert.False(ok);
        Assert.Equal("pass" + "wd.png", _receivedName!.Replace("\u202E", ""));
        Assert.DoesNotContain('/', _receivedName);
        Assert.DoesNotContain('\\', _receivedName);
        Assert.DoesNotContain('\n', _receivedName);
        Assert.DoesNotContain('\u202E', _receivedName);
        _receivedName = null;

        var (_, longOk, _) = await CallAsync(kit, token, "take_file", FileArgument(Random(100), new string('a', 400) + ".png"));
        Assert.False(longOk);
        Assert.Equal(150, _receivedName!.Length);
        Assert.EndsWith(".png", _receivedName);

        foreach (var nothing in new[] { "../", "\u202E\r\n", "   " })
        {
            _receivedName = null;
            var (_, refused, content) = await CallAsync(kit, token, "take_file", FileArgument(Random(100), nothing));
            Assert.True(refused);
            Assert.Equal("required", ToolDoorTests.Parse(content[0].GetProperty("text").GetString()!)["fields"]!["photo"]!.GetValue<string>());
            Assert.Null(_receivedName);
        }
    }

    private static TaskCompletionSource Done() { var done = new TaskCompletionSource(); done.SetResult(); return done; }

    private sealed class Stalled(long length, TaskCompletionSource release) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await release.Task;
            await stream.WriteAsync(new byte[length]);
        }

        protected override bool TryComputeLength(out long l) { l = length; return true; }
    }

    [Fact]
    public async Task What_is_not_the_file_must_fit_the_usual_limit_and_only_a_few_large_requests_are_read_at_a_time()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;

        // a small file with a large note: the whole body is over MaxBodyBytes, the file's own text is not, so it is 413 as for any other tool
        var padded = await ToolDoorTests.SendAsync(kit, ToolDoorTests.Rpc("tools/call", new { name = "take_file", arguments = new { photo = new { name = "a.png", data = Convert.ToBase64String(Random(1000)) }, note = new string('x', 100 * 1024) } }), "Bearer " + token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, padded.Status);
        // a file of the same size without the padding is fine
        Assert.False((await CallAsync(kit, token, "take_file", FileArgument(Random(300 * 1024)))).IsError);

        // two large requests of one caller are being read; the third is 429 busy before a byte of it is read; when one is done there is room again
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<HttpResponseMessage> Big()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/mcp/v1") { Content = new Stalled(200_000, release) };
            req.Content.Headers.ContentType = new("application/json");
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            return kit.Client.SendAsync(req, TestContext.Current.CancellationToken);
        }
        var first = Big();
        var second = Big();
        var busy = default(ToolDoorTests.Reply);
        for (var i = 0; i < 100 && busy is null; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            var probe = new HttpRequestMessage(HttpMethod.Post, "/api/mcp/v1") { Content = new Stalled(200_000, Done()) };
            probe.Content.Headers.ContentType = new("application/json");
            probe.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            var response = await kit.Client.SendAsync(probe, TestContext.Current.CancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) busy = new ToolDoorTests.Reply(response, JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.Clone());
        }
        Assert.NotNull(busy);
        Assert.Equal("busy", busy.ErrorCode);
        release.SetResult();
        foreach (var done in await Task.WhenAll(first, second)) Assert.Equal(HttpStatusCode.BadRequest, done.StatusCode);       // zeros are no JSON: the two were read, and answered
        Assert.False((await CallAsync(kit, token, "take_file", FileArgument(Random(300 * 1024)))).IsError);
    }

    [Fact]
    public void The_slots_hold_two_of_a_caller_and_four_of_the_app_and_give_one_back_once()
    {
        var slots = new ToolBodySlots();
        var a1 = slots.TryEnter("a");
        var a2 = slots.TryEnter("a");
        Assert.NotNull(a1);
        Assert.NotNull(a2);
        Assert.Null(slots.TryEnter("a"));
        var b1 = slots.TryEnter("b");
        var b2 = slots.TryEnter("b");
        Assert.NotNull(b1);
        Assert.NotNull(b2);
        Assert.Null(slots.TryEnter("c"));                       // four in all
        a1!.Dispose();
        a1.Dispose();                                           // twice gives back only one
        Assert.NotNull(slots.TryEnter("c"));
        Assert.Null(slots.TryEnter("c2"));
    }

    [Fact]
    public async Task An_answer_over_the_file_limit_is_file_too_large_and_sends_no_bytes_and_the_history_line_names_no_file()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;

        var (reply, isError, content) = await CallAsync(kit, token, "give_file", new { kind = "big" });
        Assert.True(isError);
        Assert.Single(content);
        Assert.Equal("file_too_large", ToolDoorTests.Parse(content[0].GetProperty("text").GetString()!)["error"]!.GetValue<string>());
        Assert.True(reply.Response.Content.Headers.ContentLength is null or < 1000);

        await CallAsync(kit, token, "give_file", new { kind = "png" });
        await CallAsync(kit, token, "take_file", FileArgument(Random(2048), "secret name.png"));
        var history = await ToolDoorTests.HistoryAsync(db);
        Assert.Equal(
            ["mia | via=token client=the_laptop tool=give_file result=file_too_large",
             "mia | via=token client=the_laptop tool=give_file result=ok",
             "mia | via=token client=the_laptop tool=take_file result=ok"], history);
        Assert.DoesNotContain(history, h => h.Contains("holiday") || h.Contains("secret name") || h.Contains(".png") || h.Contains(".txt"));
    }

    // ---- an Execute service that only reads (ServiceInfo.ReadsOnly) ----

    [Fact]
    public async Task A_reads_only_execute_tool_runs_without_approval_through_a_token_that_only_reads_and_may_answer_with_a_file()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var kit = await StartWithFileToolsAsync(db);
        await using var disposeKit = kit;
        var mia = await kit.AddPersonAsync("mia", "member");
        var (token, _) = await ToolDoorTests.TokenAsync(db, mia.Id, readOnly: true);

        var list = await ToolDoorTests.AsAsync(kit, token, "tools/list");
        var tools = list.Result.GetProperty("tools").EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!);
        Assert.True(tools["remote_check"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.False(tools["remote_check"].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.True(tools["remote_file"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());

        var (_, isError, content) = await CallAsync(kit, token, "remote_check", new { text = "abcd" });
        Assert.False(isError);
        Assert.Equal(4, ToolDoorTests.Parse(content[0].GetProperty("text").GetString()!)["size"]!.GetValue<int>());

        var (_, fileError, file) = await CallAsync(kit, token, "remote_file", new { kind = "any" });
        Assert.False(fileError);
        Assert.Equal("image", file[1].GetProperty("type").GetString());
        Assert.Equal(Png, Convert.FromBase64String(file[1].GetProperty("data").GetString()!));

        Assert.Equal(["mia | via=token client=the_laptop tool=remote_check result=ok", "mia | via=token client=the_laptop tool=remote_file result=ok"], await ToolDoorTests.HistoryAsync(db));
    }

    private static void Verify(params IService[] s)
    {
        var c = new ServiceCollection();
        foreach (var x in s) c.AddSingleton(x);
        c.BuildServiceProvider().VerifyServices();
    }

    [Fact]
    public void ReadsOnly_stops_the_start_on_a_read_a_write_another_danger_or_an_undo_and_is_fine_on_an_execute_service()
    {
        Assert.Contains("is Read", Assert.Throws<InvalidOperationException>(() => Verify(new ReadsOnlyRead())).Message);
        Assert.Contains("is Write", Assert.Throws<InvalidOperationException>(() => Verify(new ReadsOnlyWrite())).Message);
        Assert.Contains("declares the danger Routine", Assert.Throws<InvalidOperationException>(() => Verify(new ReadsOnlyRoutine())).Message);
        Assert.Contains("Undo, Preview", Assert.Throws<InvalidOperationException>(() => Verify(new ReadsOnlyUndo(), new TakeFile())).Message);
        Verify(new RemoteCheck(), new RemoteFile());
        Assert.Equal(Danger.None, new RemoteCheck().Info.Danger);
        Assert.True(new RemoteCheck().Info.IsRead);
        Assert.Equal(Danger.Routine, new ServiceInfo(Op.Execute, "items.read").Danger);                                // an Execute service that does not say so is still a change
    }

    [Fact]
    public async Task A_reads_only_service_never_tells_a_write_and_a_statement_that_writes_outside_the_audit_scope_is_refused()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var kit = await StartWithFileToolsAsync(db);
        await using var disposeKit = kit;
        _sources = kit.App.Services.GetRequiredService<DataSources>();
        var mia = await kit.AddPersonAsync("mia", "member");
        var (token, _) = await ToolDoorTests.TokenAsync(db, mia.Id);

        var (_, tells, toldContent) = await CallAsync(kit, token, "remote_tells", new { text = "x" });
        Assert.True(tells);
        Assert.Equal("internal_error", ToolDoorTests.Parse(toldContent[0].GetProperty("text").GetString()!)["error"]!.GetValue<string>());      // c.Wrote() threw

        var (_, wrote, wroteContent) = await CallAsync(kit, token, "remote_writes", new { text = "plain" });
        Assert.True(wrote);
        Assert.Equal("reads_only_wrote", ToolDoorTests.Parse(wroteContent[0].GetProperty("text").GetString()!)["error"]!.GetValue<string>());
        Assert.Contains(kit.Logs.Lines, e => e.Contains("remote_writes") && e.Contains("ReadsOnly"));

        // stopped before it was sent: a real row is not there; and a service that swallows the exception does not get away with it
        foreach (var text in new[] { "row", "swallow" })
        {
            var (_, failed, failedContent) = await CallAsync(kit, token, "remote_writes", new { text });
            Assert.True(failed);
            Assert.Equal("reads_only_wrote", ToolDoorTests.Parse(failedContent[0].GetProperty("text").GetString()!)["error"]!.GetValue<string>());
        }
        Assert.Equal(0L, await db.ScalarAsync<long>("select count(*) from sk_items"));

        var (_, audited, auditedContent) = await CallAsync(kit, token, "remote_writes", new { text = "audit" });
        Assert.False(audited);
        Assert.Equal(1, ToolDoorTests.Parse(auditedContent[0].GetProperty("text").GetString()!)["size"]!.GetValue<int>());
    }

    [Fact]
    public void The_look_of_a_write_is_found_in_the_words_of_a_statement_and_not_in_its_texts_names_or_comments()
    {
        foreach (var write in new[] { "insert into t values ($1)", "UPDATE t set a = 1", "with x as (delete from t returning *) select * from x", "select * from t for update", "call p()", "/* c */ truncate t", "drop table t" })
            Assert.True(ReadsOnlyWatch.LooksLikeWrite(write), write);
        foreach (var read in new[] { "select * from t where a = 'delete from x' and b = $1", "select \"update\" from t", "select updated_at, created_at, comment, lock_count from t -- insert", "select $$drop$$, 1 /* update */", "show server_version", "select * from t where c = 'it''s an update'" })
            Assert.False(ReadsOnlyWatch.LooksLikeWrite(read), read);
    }

    // ---- the approval of a file (decision 881): the hub signs its name, size and hash, never the bytes ----

    [Fact]
    public async Task An_approved_file_runs_only_as_the_very_file_the_hub_signed_the_short_form_of()
    {
        await using var w = await ToolStatementTests.World.CreateAsync(configure: WithFileTools);
        var bytes = Random(200_000);                                            // larger than MaxBodyBytes: the way of a real picture
        var changed = (byte[])bytes.Clone(); changed[123_456] ^= 1;
        static object Short(byte[] data, string name) => new { name, size = data.Length, sha256 = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(data)).TrimEnd('=').Replace('+', '-').Replace('/', '_') };
        var approved = new { photo = Short(bytes, "../recei\u0301pt.jpg"), note = "lunch" };
        static object Full(byte[] data, string name, string note = "lunch") => new { photo = new { name, data = Convert.ToBase64String(data) }, note };
        var before = _added;

        var (error, _) = ToolStatementTests.World.Result(await w.CallAsync("add_photo", approved, mode: "approved", sentArguments: Full(bytes, "../recei\u0301pt.jpg")));
        Assert.False(error);
        Assert.Equal(before + 1, _added);
        Assert.DoesNotContain("/", _receivedName);                             // the name is signed as sent, the service gets the cleaned one

        foreach (var (what, sent) in new (string, object)[]
        {
            ("one changed byte", Full(changed, "../recei\u0301pt.jpg")),
            ("another name", Full(bytes, "receipt.jpg")),
            ("another note", Full(bytes, "../recei\u0301pt.jpg", "dinner")),
            ("the short form in the place of the file", approved),
            ("the short form beside the bytes", new { photo = new { name = "../recei\u0301pt.jpg", size = bytes.Length, sha256 = "x", data = Convert.ToBase64String(bytes) }, note = "lunch" }),
        })
        {
            var reply = await w.CallAsync("add_photo", approved, mode: "approved", sentArguments: sent);
            Assert.True(reply.Status == HttpStatusCode.Unauthorized && reply.Error.GetProperty("data").GetProperty("reason").GetString() == "args", what);
        }
        // the hub signed the bytes themselves (the form before this one): refused as well, there is one form
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.CallAsync("add_photo", Full(bytes, "a.jpg"), mode: "approved")).Status);
        // not approved: refused by the gate, and the refusal carries the preview, made from the real bytes although the hub signed only the short form
        var (refused, said) = ToolStatementTests.World.Result(await w.CallAsync("add_photo", approved, mode: "freed", sentArguments: Full(bytes, "../recei\u0301pt.jpg")));
        Assert.True(refused);
        Assert.Equal("approval_needed", ToolDoorTests.Parse(said)["error"]!.GetValue<string>());
        Assert.Equal(bytes.Length, ToolDoorTests.Parse(said)["preview"]!["size"]!.GetValue<int>());
        Assert.Equal(before + 1, _added);
    }

    [Fact]
    public async Task The_list_names_the_argument_that_is_the_file()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, token, _) = await SignedAsync(db);
        await using var disposeKit = kit;
        var tools = (await ToolDoorTests.AsAsync(kit, token, "tools/list", new { all = true })).Result.GetProperty("tools").EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!);
        Assert.Equal("photo", tools["take_file"].GetProperty("_meta").GetProperty("file").GetString());
        Assert.False(tools["note_only"].TryGetProperty("_meta", out _));
    }
}
