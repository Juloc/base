using System.Net;
using System.Text;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The file pick (decision 886): what the page script believes (pure, run in node), the shape of the hidden values, the field without script, the dialog page behind a session, and that every source goes through the intake of the files
/// (the type by the first bytes, the largest file, nothing left on the disk after a failure). The security part is first.
/// </summary>
public class FilePickTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Range(0, 200).Select(i => (byte)i)];

    [Fact]
    public async Task A_message_of_another_origin_or_another_window_is_ignored_and_a_hidden_value_needs_the_shape_of_a_ticket()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here; the rules are still read by the test below");
        var dir = Directory.CreateTempSubdirectory("base-filepick-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "FilePick", "FilePickRules.js"), Path.Combine(dir.FullName, "FilePickRules.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "filepick-rules.test.mjs"), Path.Combine(dir.FullName, "filepick-rules.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "filepick-rules.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(Ct);
            var error = await proc.StandardError.ReadToEndAsync(Ct);
            await proc.WaitForExitAsync(Ct);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void The_script_checks_origin_and_window_and_sends_nothing_with_a_star()
    {
        var script = Repo.Read("src", "Base.Ui", "Components", "FilePick", "FilePick.js");
        var rules = Repo.Read("src", "Base.Ui", "Components", "FilePick", "FilePickRules.js");
        Assert.DoesNotContain("showModal", script);          // the one dialog of the page is the dialog host's (DIALOG-01), which fetches from this origin only
        Assert.Contains("event.origin !== filesOrigin", rules);
        Assert.Contains("w === event.source", rules);
        Assert.DoesNotContain("'*'", script);
        Assert.DoesNotContain("innerHTML", script);
        Assert.DoesNotContain("eval(", script);
    }

    [Theory]
    [InlineData("files:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", true)]
    [InlineData("drive:1AbC_def-9XyZ", true)]
    [InlineData("files:short", false)]                                              // a ticket is 43 characters
    [InlineData("files:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", false)]       // 44
    [InlineData("files:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA!", false)]
    [InlineData("drive:../../etc/passwd", false)]
    [InlineData("drive:abc", false)]
    [InlineData("dev:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", false)]
    [InlineData("http://example.com/a", false)]
    [InlineData(":x", false)]
    [InlineData("", false)]
    public void Only_files_and_drive_values_of_the_shape_of_a_ticket_or_an_id_are_taken(string value, bool ok) => Assert.Equal(ok, PickedFiles.ParsePick(value) is not null);

    [Fact]
    public void The_field_is_a_plain_file_input_without_script_and_refuses_a_name_or_an_accept_list_that_could_break_out()
    {
        var texts = HtmlWriterTests.Texts(("l", "Attachments"), ("drop.remove", "Remove {name}"), ("drop.size_b", "{n} B"), ("drop.size_k", "{n} KB"), ("drop.size_m", "{n} MB"), ("pick.choose", "Choose a file"));
        var plain = HtmlWriterTests.Render((ref Html h) => FilePick.Field("files", "l").Write(ref h), texts);
        Assert.DoesNotContain("pick-open", plain);        // an app without the pick has no dialog page: no button, nothing that cannot work
        Assert.DoesNotContain("data-dialog", plain);
        Assert.Contains("type=\"file\" name=\"files\" multiple", plain);
        var html = Render(texts, (ref Html h) => FilePick.Field("files", "l", multiple: true, accept: "image/*,.pdf").Write(ref h));
        Assert.Contains("<input class=\"pick-input\" id=\"pick-files-file\" type=\"file\" name=\"files\" multiple accept=\"image/*,.pdf\">", html);       // what a browser without script posts
        Assert.Contains("<label class=\"field-label\" for=\"pick-files-file\">Attachments</label>", html);
        Assert.Contains("href=\"/base/pick?field=pick-files&amp;multiple=1&amp;accept=image%2F%2A%2C.pdf\" data-dialog", html);       // the dialog host fetches the card
        Assert.DoesNotContain("type=\"hidden\"", html);       // the hidden values are made by the script, when a file of another source is chosen
        Assert.DoesNotContain("name=\"files.pick\"", html);
        var one = Render(texts, (ref Html h) => FilePick.Field("scan", "l", multiple: false).Write(ref h));
        Assert.DoesNotContain("multiple", one);
        foreach (var bad in new[] { "a b", "1a", "a.b", "a\"b", "", "x" + new string('y', 40) })
            Assert.Throws<ArgumentException>(() => HtmlWriterTests.Render((ref Html h) => FilePick.Field(bad, "l").Write(ref h), texts));
        foreach (var bad in new[] { "image/*\"><script>", "a;b", "x" + new string('y', 200) })
            Assert.Throws<ArgumentException>(() => HtmlWriterTests.Render((ref Html h) => FilePick.Field("files", "l", accept: bad).Write(ref h), texts));
    }

    private sealed class On : IFilePickView
    {
        public bool Enabled => true;
        public string? PickOrigin => null;
        public string? SaveOrigin => null;
        public bool Drive => false;
        public string AppId => "mail";
    }

    /// <summary>A field as the page pipeline writes it in an app that has the pick: the view is in the collector.</summary>
    private static string Render(TextSet texts, HtmlWriterTests.Write write)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, texts, uses: new PageUses { FilePick = new On() });
        write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // ---- a running app ----

    private sealed class World : IAsyncDisposable
    {
        public TestDb Db = null!;
        public StartAppKit Kit = null!;
        public RealPerson Ann = null!;
        public string Data = "";

        public static async Task<World> CreateAsync(Func<Base.Web.BaseAppOptions, Base.Web.BaseAppOptions>? options = null, int? maxMb = null)
        {
            var w = new World { Data = Path.Combine(Path.GetTempPath(), "base-pick-" + Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(w.Data);
            w.Db = await TestDb.CreateAsync(migrate: false);
            w.Kit = await StartAppKit.StartAsync(w.Db, options: options ?? (o => o with { FilePick = new FilePickOptions() }), configure: b => b.Configuration["BASE_DATA"] = w.Data);
            w.Ann = await w.Kit.AddRealPersonAsync("ann", "member");
            if (maxMb is { } m) await w.Db.ExecAsync("insert into instance_settings (key, value) values ('files.max_mb', $1::jsonb)", m.ToString());
            return w;
        }

        public string[] Stored() => Directory.Exists(Path.Combine(Data, "files")) ? Directory.GetFiles(Path.Combine(Data, "files"), "*", SearchOption.AllDirectories) : [];

        public Caller CallerOf(RealPerson who) => new(who.Id, "member", "ann", "en", "auto", null, Guid.NewGuid(), who.Who.FormToken, false);

        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(Data, true); } catch (IOException) { /* a temp folder */ }
            return new ValueTask(Task.WhenAll(Kit.DisposeAsync().AsTask(), Db.DisposeAsync().AsTask()));
        }

        /// <summary>The post of a form as a page gets it: the files of the device under <paramref name="name"/> and the hidden values of the other sources.</summary>
        public (HttpRequest Request, FormData Form) Post(string name, (string FileName, string Type, byte[] Bytes)[] files, params string[] picks)
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.ContentType = "multipart/form-data; boundary=x";
            var fields = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>();
            if (picks.Length > 0) fields[name + ".pick"] = picks;
            var collection = new FormFileCollection();
            foreach (var (fileName, type, bytes) in files)
                collection.Add(new FormFile(new MemoryStream(bytes), 0, bytes.Length, name, fileName) { Headers = new HeaderDictionary(), ContentType = type });
            var form = new FormCollection(fields, collection);
            ctx.Request.Form = form;
            return (ctx.Request, new FormData(form));
        }
    }

    [Fact]
    public async Task The_dialog_page_needs_a_session_and_writes_back_only_what_it_checked()
    {
        await using var w = await World.CreateAsync();
        var anonymous = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-files", null), Ct);
        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
        Assert.DoesNotContain("b-pickdlg", await anonymous.Content.ReadAsStringAsync(Ct));
        var page = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-files&multiple=1&accept=image%2F*%2C.pdf", w.Ann.Token), Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync(Ct);
        Assert.Contains("<b-pickdlg", html);
        Assert.Contains("data-field=\"pick-files\"", html);
        Assert.Contains("data-accept=\"image/*,.pdf\"", html);
        Assert.DoesNotContain("name=\"pick-src\"", html);          // the device alone: no switch of sources
        Assert.Contains("c/FilePick.js", html);
        // a hostile query is not written back: the field falls back to its own name, the accept list to none
        var hostile = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=%22%3E%3Cscript%3E&accept=%22%3E%3Cscript%3Ealert(1)", w.Ann.Token), Ct);
        var bad = await hostile.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("<script>alert", bad);
        Assert.DoesNotContain("data-accept=", bad);
        Assert.Contains("data-field=\"pick-file\"", bad);
    }

    [Fact]
    public async Task An_app_without_the_file_pick_has_no_dialog_page()
    {
        await using var w = await World.CreateAsync(options: o => o with { FilePick = null });
        var page = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick", w.Ann.Token), Ct);
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
    }

    [Fact]
    public async Task Every_file_of_the_device_goes_through_the_intake_the_type_is_what_the_first_bytes_say_and_a_failure_leaves_nothing()
    {
        await using var w = await World.CreateAsync(maxMb: 1);
        var picked = w.Kit.App.Services.GetRequiredService<PickedFiles>();
        var caller = w.CallerOf(w.Ann);
        // a png called .txt that claims to be html: the first bytes decide, and the name is cleaned
        var (request, form) = w.Post("files", [("../../evil.txt", "text/html", Png), ("words.txt", "application/octet-stream", Encoding.UTF8.GetBytes("Just some words.\n"))]);
        var read = await picked.ReadAsync(request, form, "files", caller, Ct);
        Assert.True(read.Ok, read.Error?.Code);
        Assert.Equal(["evil.txt", "words.txt"], read.Value.Select(f => f.Name));
        Assert.Equal(["image/png", "text/plain"], read.Value.Select(f => f.Type));
        Assert.Equal(Png.Length, read.Value[0].Size);
        Assert.Equal(Png, await ReadAll(read.Value[0].Stream));
        Assert.Equal(2, w.Stored().Count(p => !p.StartsWith(Path.Combine(w.Data, "files", "tmp") + Path.DirectorySeparatorChar, StringComparison.Ordinal)));       // the bytes lie in the data folder until they are disposed
        foreach (var f in read.Value) await f.DisposeAsync();
        Assert.Empty(w.Stored());

        // a file over the largest file (1 MB): a field error with the field's name, and the good one before it is gone again
        var big = new byte[1024 * 1024 + 1];
        (request, form) = w.Post("files", [("a.txt", "text/plain", "ok"u8.ToArray()), ("big.bin", "application/octet-stream", big)]);
        var failed = await picked.ReadAsync(request, form, "files", caller, Ct);
        Assert.False(failed.Ok);
        Assert.Equal("pick_too_large", failed.Error!.Fields!["files"]);
        Assert.Empty(w.Stored());

        // nothing chosen is an empty list, not an error; a pick value of a source this app does not have is a field error
        (request, form) = w.Post("files", []);
        Assert.Empty((await picked.ReadAsync(request, form, "files", caller, Ct)).Value);
        (request, form) = w.Post("files", [], "files:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
        Assert.Equal("pick_unavailable", (await picked.ReadAsync(request, form, "files", caller, Ct)).Error!.Fields!["files"]);
        (request, form) = w.Post("files", [], "files:not-a-ticket");
        Assert.Equal("pick_failed", (await picked.ReadAsync(request, form, "files", caller, Ct)).Error!.Fields!["files"]);
        Assert.Empty(w.Stored());
    }

    private static async Task<byte[]> ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, Ct);
        return ms.ToArray();
    }
}
