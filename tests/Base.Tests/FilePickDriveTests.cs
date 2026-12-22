using System.Net;
using System.Text;
using System.Text.Json;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Files;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Base.Tests;

/// <summary>
/// The source "Google Drive" of the file pick (decision 879): the provider and its one read-only scope, the listing door (the session, the own origin, checked ids; a person without a connection is told to connect), the Drive client (one folder
/// level, the export of a Google document as a PDF, a file over the limit refused) and that the bytes go through the intake like every source. No test asks Google. The security part is first.
/// </summary>
public class FilePickDriveTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public void Drive_is_a_read_only_google_provider_of_its_own_with_a_page_of_the_base_to_land_on()
    {
        var provider = OutsideProviders.GoogleDrive();
        Assert.Equal("google-drive", provider.Name);
        Assert.Equal(["https://www.googleapis.com/auth/drive.readonly"], provider.Scopes);
        Assert.Equal("/base/pick/drive/done", provider.ReturnPath);
        Assert.Null(provider.Problem(development: false));
        Assert.Equal(["drive.googleapis.com"], provider.GuideApis);
        Assert.Equal("/outside/google-drive/callback", provider.CallbackPath);
        // the app that offers Drive has the provider next to its own, once; one that named it itself keeps its own
        var plain = BaseApp.WithDrive(new BaseAppOptions("x", "X", typeof(FilePickDriveTests).Assembly) { FilePick = new FilePickOptions(Drive: true), Outside = new OutsideOptions([OutsideProviders.Google(["https://www.googleapis.com/auth/tasks"], "/s", static (_, _) => Task.FromResult<OutsideIdentity?>(null))]) });
        Assert.Equal(["google", "google-drive"], plain.Outside!.Providers.Select(p => p.Name));
        Assert.Equal(2, BaseApp.WithDrive(plain).Outside!.Providers.Count);
        Assert.Null(BaseApp.WithDrive(new BaseAppOptions("x", "X", typeof(FilePickDriveTests).Assembly) { FilePick = new FilePickOptions() }).Outside);
        // an app that offers Drive asks its hub for the right of the Google client, like one that names the google provider
        Assert.Contains("google", AskRules.HubAllowed(plain));
    }

    [Theory]
    [InlineData("root", true)]
    [InlineData("1AbC_def-9XyZ", true)]
    [InlineData("a/b", false)]
    [InlineData("a' or '1'='1", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    public void Only_the_ids_of_drive_go_into_a_query_or_an_address(string id, bool ok) => Assert.Equal(ok, DriveClient.IdOk(id));

    [Fact]
    public async Task One_folder_is_listed_with_its_own_token_and_what_is_not_an_id_is_left_out()
    {
        var stub = new Stub(r => Json("""
            {"nextPageToken":"CUR_1","files":[
              {"id":"F1","name":"Urlaub","mimeType":"application/vnd.google-apps.folder"},
              {"id":"D1","name":"Plan.pdf","mimeType":"application/pdf","size":"1048576","modifiedTime":"2026-12-03T10:00:00Z"},
              {"id":"D2","name":"Haushalt","mimeType":"application/vnd.google-apps.spreadsheet"},
              {"id":"../x","name":"Evil","mimeType":"text/plain"},
              {"name":"No id","mimeType":"text/plain"}]}
            """));
        using var client = new DriveClient(stub);
        var (failure, listing) = await client.ListAsync("TOKEN", "root", null, Ct);
        Assert.Equal(DriveFailure.None, failure);
        Assert.Equal([new DriveFolder("F1", "Urlaub")], listing!.Folders);
        Assert.Equal(["D1", "D2"], listing.Files.Select(f => f.Id));
        Assert.Equal((1048576L, "application/pdf"), (listing.Files[0].Size, listing.Files[0].Type));
        Assert.Equal(0, listing.Files[1].Size);          // a Google document has no size of its own
        Assert.Equal("CUR_1", listing.Next);
        var request = Assert.Single(stub.Seen);
        Assert.Equal("Bearer TOKEN", request.Headers.Authorization!.ToString());
        Assert.Equal("www.googleapis.com", request.RequestUri!.Host);
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        Assert.Equal("'root' in parents and trashed = false and mimeType != 'application/vnd.google-apps.shortcut'", query["q"]);
        Assert.Equal("100", query["pageSize"]);
        // a folder that is not an id, or a cursor with odd characters, never reaches the network
        Assert.Equal(DriveFailure.Failed, (await client.ListAsync("TOKEN", "a' or '1'='1", null, Ct)).Failure);
        Assert.Equal(DriveFailure.Failed, (await client.ListAsync("TOKEN", "root", "a&b=c", Ct)).Failure);
        Assert.Single(stub.Seen);
        // a refused token and any other refusal are different
        using var refused = new DriveClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        Assert.Equal(DriveFailure.Rejected, (await refused.ListAsync("T", "root", null, Ct)).Failure);
        using var forbidden = new DriveClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));
        Assert.Equal(DriveFailure.Failed, (await forbidden.ListAsync("T", "root", null, Ct)).Failure);
    }

    [Fact]
    public async Task A_file_is_downloaded_a_google_document_is_exported_as_a_pdf_and_a_file_over_the_limit_is_not_read()
    {
        var stub = new Stub(r => r.RequestUri!.AbsolutePath.EndsWith("/D1", StringComparison.Ordinal) && r.RequestUri.Query.Contains("fields")
            ? Json("""{"id":"D1","name":"Plan.pdf","mimeType":"application/pdf","size":"5"}""")
            : r.RequestUri.AbsolutePath.EndsWith("/D2", StringComparison.Ordinal) ? Json("""{"id":"D2","name":"Haushalt","mimeType":"application/vnd.google-apps.spreadsheet"}""")
            : r.RequestUri.AbsolutePath.EndsWith("/D3", StringComparison.Ordinal) ? Json("""{"id":"D3","name":"Big.bin","mimeType":"application/octet-stream","size":"500"}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-1.7"u8.ToArray()) });
        using var client = new DriveClient(stub);
        var (failure, opened) = await client.OpenAsync("TOKEN", "D1", 1000, Ct);
        Assert.Equal(DriveFailure.None, failure);
        using (opened)
        {
            Assert.Equal("Plan.pdf", opened!.Name);
            Assert.Equal("%PDF-1.7", await new StreamReader(opened.Stream).ReadToEndAsync(Ct));
        }
        Assert.Contains(stub.Seen, r => r.RequestUri!.ToString().EndsWith("/D1?alt=media", StringComparison.Ordinal));
        Assert.All(stub.Seen, r => Assert.Equal("Bearer TOKEN", r.Headers.Authorization!.ToString()));
        // a Google document has no bytes: it is exported as a PDF and the name says so
        (failure, opened) = await client.OpenAsync("TOKEN", "D2", 1000, Ct);
        Assert.Equal(DriveFailure.None, failure);
        Assert.Equal("Haushalt.pdf", opened!.Name);
        opened.Dispose();
        Assert.Contains(stub.Seen, r => r.RequestUri!.ToString().Contains("/D2/export?mimeType=application%2Fpdf", StringComparison.Ordinal));
        // 500 bytes against a limit of 100: refused by its own size, the file is never asked for
        var before = stub.Seen.Count;
        Assert.Equal(DriveFailure.TooLarge, (await client.OpenAsync("TOKEN", "D3", 100, Ct)).Failure);
        Assert.Equal(before + 1, stub.Seen.Count);          // the metadata only
        Assert.Equal(DriveFailure.Failed, (await client.OpenAsync("TOKEN", "root", 100, Ct)).Failure);
        Assert.Equal(DriveFailure.Failed, (await client.OpenAsync("TOKEN", "../x", 100, Ct)).Failure);
    }

    private sealed class World : IAsyncDisposable
    {
        public TestDb Db = null!;
        public StartAppKit Kit = null!;
        public RealPerson Ann = null!;
        public string Data = "";

        public static async Task<World> CreateAsync(bool drive = true, int? maxMb = null)
        {
            var w = new World { Data = Path.Combine(Path.GetTempPath(), "base-pickdrive-" + Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(w.Data);
            w.Db = await TestDb.CreateAsync(migrate: false);
            w.Kit = await StartAppKit.StartAsync(w.Db, options: o => o with { FilePick = new FilePickOptions(Drive: drive) }, configure: b => b.Configuration["BASE_DATA"] = w.Data);
            w.Ann = await w.Kit.AddRealPersonAsync("ann", "member");
            if (maxMb is { } m) await w.Db.ExecAsync("insert into instance_settings (key, value) values ('files.max_mb', $1::jsonb)", m.ToString());
            return w;
        }

        public HttpRequestMessage ListRequest(string query, TestPerson? who, bool header = true, string? site = null)
        {
            var req = Kit.Get(FilePick.DrivePath + query, who?.Token);
            if (header) req.Headers.Add("X-Base", "1");
            if (site is not null) req.Headers.Add("Sec-Fetch-Site", site);
            return req;
        }

        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(Data, true); } catch (IOException) { /* a temp folder */ }
            return new ValueTask(Task.WhenAll(Kit.DisposeAsync().AsTask(), Db.DisposeAsync().AsTask()));
        }
    }

    [Fact]
    public async Task The_listing_needs_the_session_and_the_own_origin_checks_what_it_is_given_and_tells_a_person_without_a_connection_to_connect()
    {
        await using var w = await World.CreateAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await w.Kit.Client.SendAsync(w.ListRequest("", null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await w.Kit.Client.SendAsync(w.ListRequest("", w.Ann.Who, header: false), Ct)).StatusCode);          // not from the page's script
        Assert.Equal(HttpStatusCode.Forbidden, (await w.Kit.Client.SendAsync(w.ListRequest("", w.Ann.Who, site: "cross-site"), Ct)).StatusCode);
        foreach (var bad in new[] { "?folder=a%27%20or%20%271%27%3D%271", "?folder=../x", "?cursor=a%26b%3Dc", "?folder=root&cursor=a%20b" })
            Assert.Equal(HttpStatusCode.BadRequest, (await w.Kit.Client.SendAsync(w.ListRequest(bad, w.Ann.Who), Ct)).StatusCode);
        // nobody connected Google for this person: the answer says where to connect, never an error and never a token
        var answer = await w.Kit.Client.SendAsync(w.ListRequest("?folder=root", w.Ann.Who), Ct);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(Ct));
        Assert.Equal("/outside/google-drive/connect", doc.RootElement.GetProperty("connect").GetString());
        Assert.False(doc.RootElement.TryGetProperty("folders", out _));
        // an app without the Drive source has no such door
        await using var without = await World.CreateAsync(drive: false);
        Assert.Equal(HttpStatusCode.NotFound, (await without.Kit.Client.SendAsync(without.ListRequest("", without.Ann.Who), Ct)).StatusCode);
        var dialog = await (await without.Kit.Client.SendAsync(without.Kit.Get("/base/pick?field=pick-a", without.Ann.Token), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("value=\"drive\"", dialog);
    }

    [Fact]
    public async Task The_dialog_offers_the_source_with_a_connect_button_that_posts_to_the_door_of_the_provider()
    {
        await using var w = await World.CreateAsync();
        var html = await (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick?field=pick-a", w.Ann.Token), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("value=\"drive\"", html);
        Assert.Contains("data-url=\"/base/pick/drive\"", html);
        Assert.Contains("data-post=\"/outside/google-drive/connect\"", html);
        Assert.Contains($"data-token=\"{w.Ann.Who.FormToken}\"", html);
        Assert.DoesNotContain("<form", html[html.IndexOf("data-pane=\"drive\"", StringComparison.Ordinal)..]);          // the dialog host posts every form of its card by fetch: the script makes its own
        // the page the person lands on after Google needs the session, and says what happened
        var landing = await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/drive/done?outside=google-drive&result=denied", w.Ann.Token), Ct);
        Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
        Assert.Contains("data-state=\"denied\"", await landing.Content.ReadAsStringAsync(Ct));
        Assert.NotEqual(HttpStatusCode.OK, (await w.Kit.Client.SendAsync(w.Kit.Get("/base/pick/drive/done?outside=google-drive&result=ready", null), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_drive_file_goes_through_the_intake_and_a_person_without_a_connection_gets_a_field_error()
    {
        await using var w = await World.CreateAsync(maxMb: 1);
        var s = w.Kit.App.Services;
        var caller = new Caller(w.Ann.Id, "member", "ann", "en", "auto", null, Guid.NewGuid(), w.Ann.Who.FormToken, false);
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
        using var client = new DriveClient(new Stub(r => r.RequestUri!.Query.Contains("fields")
            ? Json("""{"id":"D1","name":"../scan.txt","mimeType":"text/plain","size":"12"}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) }));
        var picked = new PickedFiles(s.GetRequiredService<Base.Data.DataSources>(), s.GetRequiredService<FileDisk>(), s.GetRequiredService<FileUploads>(), [new Fixed(client)], NullLogger<PickedFiles>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Request.ContentType = "multipart/form-data; boundary=x";
        var form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["scan.pick"] = "drive:DRIVEFILE1" }, new FormFileCollection());
        ctx.Request.Form = form;
        var read = await picked.ReadAsync(ctx.Request, new FormData(form), "scan", caller, Ct);
        Assert.True(read.Ok, read.Error?.Code);
        var file = Assert.Single(read.Value);
        Assert.Equal(("scan.txt", "image/png"), (file.Name, file.Type));          // the first bytes decide, the name is cleaned
        await file.DisposeAsync();
        // the real source, for a person who never connected Google: unavailable, said at the field
        var real = s.GetServices<IPickSource>().Single(x => x.Kind == "drive");
        var failed = await real.OpenAsync("D1", caller, 1000, Ct);
        Assert.Equal("pick_unavailable", failed.Error!.Code);
    }

    /// <summary>The same call the base's source makes with a person's token, with a token of the test.</summary>
    private sealed class Fixed(DriveClient client) : IPickSource
    {
        public string Kind => "drive";

        public async Task<Result<PickOpened>> OpenAsync(string id, Caller caller, long maxBytes, CancellationToken ct)
        {
            var (failure, opened) = await client.OpenAsync("TOKEN", id, maxBytes, ct);
            return failure == DriveFailure.None ? opened! : Error.Invalid("pick_failed", "x");
        }
    }
}
