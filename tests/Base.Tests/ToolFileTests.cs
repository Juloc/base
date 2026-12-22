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

    [Tool(Main = true)]
    private sealed class TakeFile : Service<TakeIn, Seen>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<Seen>> Run(Call<TakeIn> c) { _received = c.In.Photo.Data; return ValueTask.FromResult<Result<Seen>>(new Seen(c.In.Photo.Data.Length)); }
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

    private sealed class ReadsOnlyRead : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Read, "items.read") { ReadsOnly = true }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyWrite : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Write, "items.write") { ReadsOnly = true }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyRoutine : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true, Danger = Danger.Routine }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }
    private sealed class ReadsOnlyUndo : Service<Want, Seen> { public override ServiceInfo Info => new(Op.Execute, "items.read") { ReadsOnly = true, Undo = typeof(TakeFile) }; protected override ValueTask<Result<Seen>> Run(Call<Want> c) => ValueTask.FromResult<Result<Seen>>(new Seen(0)); }

    [Tool] private sealed class TwoFilesTool : Service<TwoFiles, None> { public override ServiceInfo Info => new(Op.Read, "items.read"); protected override ValueTask<Result<None>> Run(Call<TwoFiles> c) => ValueTask.FromResult<Result<None>>(new None()); }
    [Tool] private sealed class WriteGivesFile : Service<Want, ToolFileAnswer> { public override ServiceInfo Info => new(Op.Write, "items.write"); protected override ValueTask<Result<ToolFileAnswer>> Run(Call<Want> c) => ValueTask.FromResult<Result<ToolFileAnswer>>(Error.NotFound()); }

    private static Task<StartAppKit> StartWithFileToolsAsync(TestDb db, Func<BaseAppOptions, BaseAppOptions>? options = null) =>
        StartAppKit.StartAsync(db, options: options, configure: b =>
        {
            foreach (var service in new IService[] { new TakeFile(), new NoteOnly(), new GiveFile(), new RemoteCheck(), new RemoteFile() }) b.Services.AddSingleton(service);
        });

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
}
