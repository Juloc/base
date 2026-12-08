using System.Net;
using Base.Accounts;
using Base.Web;
using Base.Web.Desk;
using Microsoft.Extensions.DependencyInjection;
using StartApp;

namespace Base.Tests;

/// <summary>
/// The real icons of other apps on the desk's tiles (decision 414, SEC-02): the door needs a session, an unknown id is a 404, a good PNG of the app is passed on as it is, and everything else (not a PNG, a redirect, too much, a wrong size) is
/// replaced by a picture the base draws, so foreign bytes never reach the browser. A fetch is made once per window.
/// </summary>
public class DeskIconTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A PNG head the check reads: signature, the IHDR chunk with the size, some more bytes.</summary>
    private static byte[] Png(uint side = 192)
    {
        var b = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
        foreach (var v in new[] { side, side }) b.AddRange([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
        b.AddRange(Enumerable.Range(0, 100).Select(i => (byte)i));
        return [.. b];
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Calls;
        public Uri? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Last = request.RequestUri;
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Ok(byte[] bytes, string type = "image/png") => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) { Headers = { { "Content-Type", type } } } };

    private static async Task<(StartAppKit Kit, TestPerson Who)> StartAsync(TestDb db, Handler handler)
    {
        var kit = await StartAppKit.StartAsync(db,
            options: o => o with { Desk = new DeskOptions { AppIcons = id => id == "todo" ? new ForeignAppIcon("http://todo.example:8080", "check", 218) : null }, Connect = StartAppHost.ConnectDemo },
            configure: b => b.Services.AddSingleton(new DeskIconHttp(new HttpClient(handler))));
        return (kit, await kit.AddPersonAsync("Test Member", "member", "en"));
    }

    private static async Task<(HttpResponseMessage Response, byte[] Body)> GetAsync(StartAppKit kit, TestPerson? who, string id)
    {
        var response = await kit.Client.SendAsync(kit.Get(DeskPaths.Icon(id), who?.Token), Ct);
        return (response, await response.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task Without_a_session_the_door_refuses_and_an_unknown_app_is_a_404()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var handler = new Handler(_ => Ok(Png()));
        var (kit, who) = await StartAsync(db, handler);
        await using var _ = kit;
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(kit, null, "todo")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(kit, who, "unknown")).Response.StatusCode);
        Assert.Equal(0, handler.Calls);                                                    // nothing was asked of an app for a stranger or an unknown id
        Assert.Throws<ArgumentException>(() => DeskPaths.Icon("../x"));
    }

    [Fact]
    public async Task A_good_png_of_the_app_is_passed_on_byte_equal_with_strict_headers_and_asked_once_per_window()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var png = Png();
        var handler = new Handler(_ => Ok(png));
        var (kit, who) = await StartAsync(db, handler);
        await using var _ = kit;
        var (response, body) = await GetAsync(kit, who, "todo");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(png, body);
        Assert.Equal("http://todo.example:8080/icon-192.png", handler.Last!.ToString());
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("default-src 'none'; sandbox", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(response.Headers.CacheControl!.Private);
        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl.MaxAge);
        await GetAsync(kit, who, "todo");
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("svg")]
    [InlineData("redirect")]
    [InlineData("big")]
    [InlineData("tiny")]
    public async Task Whatever_is_not_a_small_png_is_replaced_by_the_picture_the_base_draws_and_a_failure_is_not_asked_again(string kind)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var foreign = kind switch { "svg" => "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray(), "big" => [.. Png(), .. new byte[DeskIcons.MaxBytes]], "tiny" => Png(8), _ => Png() };
        var handler = new Handler(_ => kind == "redirect"
            ? new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("http://elsewhere.example/icon.png") } }
            : Ok(foreign, kind == "svg" ? "image/svg+xml" : "image/png"));
        var (kit, who) = await StartAsync(db, handler);
        await using var _ = kit;
        var (response, body) = await GetAsync(kit, who, "todo");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));        // drawn here: a PNG
        Assert.NotEqual(foreign, body);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(kit, who, "todo")).Response.StatusCode);
        Assert.Equal(1, handler.Calls);
    }
}
