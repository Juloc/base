using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Base.Service;
using Base.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>A vendored browser library (decision 420, CODE-06, SEC-02) and the style nonce of a page that declares it.</summary>
public sealed class VendorTests
{
    private static readonly byte[] Js = "export const tiny = 1;\n"u8.ToArray();

    /// <summary>A bare host with only the files of the look: a tiny made-up library under <c>v/tiny/</c>, as an app's <c>Vendor/tiny/</c> folder would make it.</summary>
    private static async Task<(WebApplication App, HttpClient Client, Assets Assets)> HostAsync(params (string Path, byte[] Bytes)[] extra)
    {
        var files = new Dictionary<string, byte[]> { ["v/tiny/tiny.js"] = Js, ["v/tiny/tiny.css"] = "a{}"u8.ToArray(), ["v/tiny/fonts/f.woff2"] = [1, 2, 3] };
        foreach (var (p, b) in extra) files[p] = b;
        var assets = new Assets([typeof(Page).Assembly], files);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        assets.Map(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return (app, app.GetTestClient(), assets);
    }

    [Fact]
    public async Task A_vendored_file_is_served_under_the_build_id_with_the_strict_headers_and_long_caching()
    {
        var (app, client, assets) = await HostAsync();
        await using var _ = app;
        var ct = TestContext.Current.CancellationToken;
        Assert.True(assets.Has("v/tiny/tiny.js"));
        var r = await client.GetAsync(assets.Url("v/tiny/tiny.js"), ct);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("text/javascript", r.Content.Headers.ContentType!.MediaType);
        Assert.Contains("immutable", r.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(SecurityHeaders.Csp, r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("text/css", (await client.GetAsync(assets.Url("v/tiny/tiny.css"), ct)).Content.Headers.ContentType!.MediaType);
        Assert.Equal("font/woff2", (await client.GetAsync(assets.Url("v/tiny/fonts/f.woff2"), ct)).Content.Headers.ContentType!.MediaType);
        // another build id, no listing of a folder, a file that is not there
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/a/0000000000000000/v/tiny/tiny.js", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(assets.Url("v/tiny/"), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(assets.Url("v/tiny"), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(assets.Url("v/tiny/LICENSE"), ct)).StatusCode);
    }

    [Theory]
    [InlineData("v/tiny/../../app.css")]
    [InlineData("v/tiny/%2e%2e/tiny.js")]
    [InlineData("v/tiny/..%2ftiny.js")]
    [InlineData("v/tiny/%2e%2e%2f%2e%2e%2fapp.css")]
    [InlineData("v/tiny%5ctiny.js")]
    [InlineData("v//tiny/tiny.js")]
    [InlineData("v/tiny/tiny.html")]
    [InlineData("/etc/passwd")]
    public async Task A_path_that_climbs_or_names_another_type_is_404(string path)
    {
        var (app, client, assets) = await HostAsync();
        await using var _ = app;
        var r = await client.GetAsync("/a/" + assets.BuildId + "/" + path, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Theory]
    [InlineData("v/tiny/x.svg", "<svg/>")]
    [InlineData("v/tiny/x.html", "<p>")]
    [InlineData("v/tiny/x.wasm", "\0asm")]
    [InlineData("v/tiny/x.map", "{}")]
    [InlineData("v/tiny/../x.js", "1")]
    [InlineData("v/tiny/.hidden.js", "1")]
    [InlineData("v/tiny\\x.js", "1")]
    [InlineData("v/tiny/a b.js", "1")]
    [InlineData("v/tiny/%2e.js", "1")]
    [InlineData("v/x.js", "1")]
    public void A_vendored_file_of_a_wrong_name_or_type_stops_the_start(string path, string content) =>
        Assert.Throws<InvalidOperationException>(() => new Assets([typeof(Page).Assembly], new Dictionary<string, byte[]> { [path] = System.Text.Encoding.UTF8.GetBytes(content) }));

    [Fact]
    public void A_vendored_file_over_the_size_cap_stops_the_start() =>
        Assert.Throws<InvalidOperationException>(() => new Assets([typeof(Page).Assembly], new Dictionary<string, byte[]> { ["v/tiny/big.js"] = new byte[Assets.VendoredMaxBytes + 1] }));

    // ---- the style nonce (SEC-02) ----

    [Page("/probe-plain", PageAttribute.Public)]
    public sealed class PlainProbe : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) { page.Title("settings.title"); }
    }

    [Page("/probe-nonce", PageAttribute.Public, StyleNonce = true)]
    public sealed class NonceProbe : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) { page.Title("settings.title"); }
    }

    private static Task<StartAppKit> StartAsync(TestDb db) =>
        StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(PlainProbe) || t == typeof(NonceProbe), typeof(VendorTests).Assembly));

    private static async Task<(string Csp, string Html)> GetAsync(StartAppKit kit, string url)
    {
        var r = await kit.Client.SendAsync(kit.Get(url), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (r.Headers.GetValues("Content-Security-Policy").Single(), await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_page_without_the_opt_in_has_no_nonce_and_the_policy_as_before_and_the_opt_in_page_has_a_fresh_nonce_each_time()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);

        var (plainCsp, plainHtml) = await GetAsync(kit, "/probe-plain");
        Assert.Equal(SecurityHeaders.Csp, plainCsp);
        Assert.DoesNotContain("nonce", plainCsp);
        Assert.DoesNotContain("style-nonce", plainHtml);

        var (a, htmlA) = await GetAsync(kit, "/probe-nonce");
        var (b, htmlB) = await GetAsync(kit, "/probe-nonce");
        var na = Regex.Match(a, "style-src-elem 'self' 'nonce-([A-Za-z0-9_-]{22})';").Groups[1].Value;
        var nb = Regex.Match(b, "style-src-elem 'self' 'nonce-([A-Za-z0-9_-]{22})';").Groups[1].Value;
        Assert.NotEmpty(na);
        Assert.NotEqual(na, nb);                                        // 128 bits, new for each answer
        Assert.Contains($"<meta name=\"style-nonce\" content=\"{na}\">", htmlA);
        Assert.Contains($"content=\"{nb}\"", htmlB);
        Assert.DoesNotContain(na, htmlB);

        // nothing else moved: script-src and style-src (so the style attributes) are exactly the strict ones, and the nonce is in no other directive
        Assert.Equal(SecurityHeaders.Csp.Replace("style-src 'self';", $"style-src 'self'; style-src-elem 'self' 'nonce-{na}';"), a);
        Assert.Contains("script-src 'self';", a);
        Assert.DoesNotContain("unsafe-inline", a);
        Assert.Single(Regex.Matches(a, "nonce-"));
        // and the next plain page is untouched again
        Assert.Equal(SecurityHeaders.Csp, (await GetAsync(kit, "/probe-plain")).Csp);
    }

    /// <summary>The pages that loosen <c>style-src-elem</c> are listed here: a page that opts in by accident fails this test (SEC-02, decision 420). An app lists its own the same way.</summary>
    [Fact]
    public void Only_the_listed_pages_declare_the_style_nonce()
    {
        var found = new[] { typeof(Page).Assembly, typeof(Base.Web.BaseApp).Assembly, typeof(StartApp.StartAppHost).Assembly }
            .SelectMany(a => a.GetTypes())
            .Where(t => t.GetCustomAttribute<PageAttribute>() is { StyleNonce: true })
            .Select(t => t.FullName!).Order().ToArray();
        Assert.Empty(found);                                            // the base and the start app have none
    }

    // ---- the licence and the version travel with the library (decision 702) ----

    private static (string, Func<Stream>) Res(string name, string text) => (name, () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)));
    private static (string, Func<Stream>) Res(string name, byte[] bytes) => (name, () => new MemoryStream(bytes));
    private static readonly (string, Func<Stream>) TinyFile = Res("assets/v/tiny/tiny.js", "x");

    [Fact]
    public void A_vendored_library_without_LICENSE_or_VERSION_stops_the_start()
    {
        var ok = VendorLicences.Read([TinyFile, Res("vendor/tiny/LICENSE", "MIT"), Res("vendor/tiny/VERSION", "1.0.0\n")]);
        Assert.Equal(new VendoredLibrary("tiny", "1.0.0", "MIT"), Assert.Single(ok));
        var noLicence = Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([TinyFile, Res("vendor/tiny/VERSION", "1.0.0")]));
        Assert.Contains("'tiny'", noLicence.Message);
        Assert.Contains("LICENSE", noLicence.Message);
        var noVersion = Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([TinyFile, Res("vendor/tiny/LICENSE", "MIT")]));
        Assert.Contains("'tiny'", noVersion.Message);
        Assert.Contains("VERSION", noVersion.Message);
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([TinyFile, Res("vendor/tiny/LICENSE", "  \n"), Res("vendor/tiny/VERSION", "1")]));
        Assert.Empty(VendorLicences.Read([Res("assets/app.css", "a{}")]));           // no vendored file, nothing to ask for
    }

    [Fact]
    public void A_LICENSE_without_files_stops_the_start()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([Res("vendor/ghost/LICENSE", "MIT"), Res("vendor/ghost/VERSION", "1")]));
        Assert.Contains("'ghost'", ex.Message);
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([Res("vendor/ghost/VERSION", "1")]));
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([Res("vendor/ghost/NOTES", "x")]));        // only these two names
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read([TinyFile, Res("vendor/tiny/LICENSE", "MIT"), Res("vendor/tiny/VERSION", "1"), Res("vendor/tiny/sub/LICENSE", "MIT")]));
    }

    [Fact]
    public void A_VERSION_of_two_lines_or_a_LICENSE_over_64_KiB_stops_the_start()
    {
        (string, Func<Stream>)[] With(params (string, Func<Stream>)[] more) => [TinyFile, .. more];
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read(With(Res("vendor/tiny/LICENSE", "MIT"), Res("vendor/tiny/VERSION", "1.0\n2.0\n"))));
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read(With(Res("vendor/tiny/LICENSE", "MIT"), Res("vendor/tiny/VERSION", new string('1', VendorLicences.VersionMaxChars + 1)))));
        Assert.Equal(VendorLicences.VersionMaxChars, VendorLicences.Read(With(Res("vendor/tiny/LICENSE", "MIT"), Res("vendor/tiny/VERSION", new string('1', VendorLicences.VersionMaxChars)))).Single().Version.Length);
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read(With(Res("vendor/tiny/LICENSE", new string('a', VendorLicences.LicenceMaxBytes + 1)), Res("vendor/tiny/VERSION", "1"))));
        Assert.Equal(VendorLicences.LicenceMaxBytes, VendorLicences.Read(With(Res("vendor/tiny/LICENSE", new string('a', VendorLicences.LicenceMaxBytes)), Res("vendor/tiny/VERSION", "1"))).Single().Licence.Length);
        Assert.Throws<InvalidOperationException>(() => VendorLicences.Read(With(Res("vendor/tiny/LICENSE", new byte[] { 0xFF, 0xFE, 0x41 }), Res("vendor/tiny/VERSION", "1"))));      // not UTF-8
    }

    /// <summary>The made-up library of the test assembly (<c>Vendor/tiny/</c>): its file as an app embeds it, its LICENSE and VERSION outside assets/.</summary>
    private static Assets TinyAssets() => new([typeof(Page).Assembly, typeof(VendorTests).Assembly]);

    [Fact]
    public async Task LICENSE_and_VERSION_are_never_served_under_the_asset_address()
    {
        var assets = TinyAssets();
        var lib = Assert.Single(assets.Libraries);
        Assert.Equal("tiny", lib.Name);
        Assert.StartsWith("0.1.2", lib.Version);
        Assert.True(assets.Has("v/tiny/tiny.js"));
        Assert.False(assets.Has("v/tiny/LICENSE"));
        Assert.False(assets.Has("v/tiny/VERSION"));
        Assert.False(assets.Has("vendor/tiny/LICENSE"));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        assets.Map(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(assets.Url("v/tiny/tiny.js"), TestContext.Current.CancellationToken)).StatusCode);
        foreach (var path in new[] { "v/tiny/LICENSE", "v/tiny/VERSION", "vendor/tiny/LICENSE", "vendor/tiny/VERSION", "assets/v/tiny/LICENSE", "tiny/LICENSE" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(assets.Url(path), TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task The_licence_page_needs_a_session_and_escapes_the_licence_text()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var jul = await kit.AddRealPersonAsync("jul", "member");
        var tiny = TinyAssets().Libraries;

        // the start app ships no library: the empty state, for a member too
        var (none, noneHtml) = await kit.VisitAsync("/settings/licences", jul.Who);
        Assert.Equal(HttpStatusCode.OK, none.StatusCode);
        Assert.Contains("Licences", StartAppKit.Plain(noneHtml));
        Assert.Contains("No library of someone else", StartAppKit.Plain(noneHtml));

        kit.App.Services.GetRequiredService<Assets>().Libraries = tiny;
        var (anon, anonHtml) = await kit.VisitAsync("/settings/licences", null);
        Assert.NotEqual(HttpStatusCode.OK, anon.StatusCode);
        Assert.DoesNotContain("Tiny licence", anonHtml);

        var (ok, html) = await kit.VisitAsync("/settings/licences", jul.Who);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("tiny", StartAppKit.Plain(html));
        Assert.Contains("Version 0.1.2", StartAppKit.Plain(html));
        Assert.Contains("<details", html);
        Assert.DoesNotContain("<details open", html);                                   // closed
        Assert.Contains("&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &amp;", html.Replace("&#34;", "&quot;"));
        Assert.DoesNotContain("<script>alert", html);
        Assert.DoesNotContain("<b>bold</b>", html);
    }
}
