using System.Net;
using System.Reflection;
using System.Text.Json;
using Base.Web;
using StartApp;

namespace Base.Tests;

/// <summary>The designed icons are opt-in (<see cref="BaseAppOptions.AppIcon"/>): the app serves its own set, an app without the option is unchanged, an unknown id stops the start.</summary>
public class AppIconSetTests
{
    private static readonly string[] Paths =
        ["/icon.svg", "/icon-maskable.svg", "/icon-192.png", "/icon-512.png", "/icon-maskable-512.png", "/apple-touch-icon.png", "/favicon.svg", "/favicon-32.png", "/favicon.ico"];

    private static byte[] Own(string id, string path)
    {
        using var s = typeof(AppIcons).Assembly.GetManifestResourceStream("appicons/" + id + path)!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    private static string Type(string path) => path.EndsWith(".svg") ? "image/svg+xml" : path.EndsWith(".ico") ? "image/x-icon" : "image/png";

    [Fact]
    public async Task An_opted_in_app_serves_every_file_of_its_own_set_with_its_content_type()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "finance" });
        foreach (var path in Paths)
        {
            var r = await kit.Client.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal(Type(path), r.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Own("finance", path), await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Two_ids_serve_different_pictures()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "paper" });
        var bytes = await kit.Client.GetByteArrayAsync("/icon-512.png", TestContext.Current.CancellationToken);
        Assert.Equal(Own("paper", "/icon-512.png"), bytes);
        Assert.NotEqual(Own("finance", "/icon-512.png"), bytes);
    }

    [Fact]
    public async Task The_manifest_of_an_opted_in_app_lists_the_same_icons_as_before()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "finance" });
        var m = JsonDocument.Parse(await kit.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)).RootElement;
        var icons = m.GetProperty("icons").EnumerateArray().Select(i => (i.GetProperty("src").GetString()!.Split("?v=")[0], i.GetProperty("sizes").GetString(), i.GetProperty("type").GetString(), i.GetProperty("purpose").GetString())).ToArray();
        Assert.Equal([("/icon-192.png", "192x192", "image/png", "any"), ("/icon-512.png", "512x512", "image/png", "any"), ("/icon-maskable-512.png", "512x512", "image/png", "maskable"), ("/icon.svg", "any", "image/svg+xml", "any"), ("/icon-badge-96.png", "96x96", "image/png", "monochrome")], icons);
        // decision 1092: each address carries the mark of its own picture, so an installed app sees that an icon is new
        foreach (var src in m.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("src").GetString()!))
            Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(await kit.Client.GetByteArrayAsync(src, TestContext.Current.CancellationToken)))[..10], src.Split("?v=")[1]);
    }

    [Fact]
    public async Task The_head_of_an_opted_in_app_links_the_favicons_and_the_apple_touch_icon()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "finance" });
        var member = await kit.AddPersonAsync("mia", "member");
        var html = (await kit.VisitAsync("/items/new", member)).Html;
        Assert.Contains("<link rel=\"icon\" type=\"image/svg+xml\" href=\"/favicon.svg\">", html);
        Assert.Contains("<link rel=\"icon\" type=\"image/png\" sizes=\"32x32\" href=\"/favicon-32.png\">", html);
        Assert.Contains("href=\"/favicon.ico\"", html);
        Assert.Contains("<link rel=\"apple-touch-icon\" href=\"/apple-touch-icon.png\">", html);
        Assert.DoesNotContain("href=\"/icon.svg\"", html);
    }

    [Fact]
    public async Task An_app_without_the_option_keeps_its_drawn_icons_its_manifest_and_its_head()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("mia", "member");
        var html = (await kit.VisitAsync("/items/new", member)).Html;
        Assert.Contains("<link rel=\"icon\" type=\"image/svg+xml\" href=\"/icon.svg\"><link rel=\"apple-touch-icon\" href=\"/apple-touch-icon.png\">", html);
        Assert.DoesNotContain("favicon", html);
        using var drawn = await kit.Client.GetAsync("/favicon.ico", TestContext.Current.CancellationToken);       // the drawn icon, a PNG a browser takes under this name
        Assert.Equal("image/png", drawn.Content.Headers.ContentType?.MediaType);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], (await drawn.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))[..4]);
        foreach (var path in new[] { "/favicon.svg", "/favicon-32.png" })
            Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode);
        var icon = await kit.Client.GetByteArrayAsync("/icon-512.png", TestContext.Current.CancellationToken);
        Assert.NotEqual(Own("finance", "/icon-512.png"), icon);
        // but for the marks of the pictures (decision 1092) the manifest of an opted-in app is byte for byte the one of a plain app
        static string Plain(string manifest) => System.Text.RegularExpressions.Regex.Replace(manifest, @"\?v=[0-9a-f]{10}", "");
        await using var set = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "finance" });
        Assert.Equal(Plain(await kit.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)), Plain(await set.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)));
    }

    // decision 1089: the julos picture is not its glyph "bookmark", so the set brings the one-colour mark of the badge: the house and its four squares, as the rasteriser reads it
    [Fact]
    public void The_julos_set_brings_its_own_badge_drawing()
    {
        var shape = Assert.Single(Raster.Shapes(File.ReadAllText(Path.Combine(Repo.Root, "src/Base.Web/AppIcons/julos/badge.svg"))));
        Assert.Equal(5, shape.Rings!.Count);
        Assert.All(shape.Rings.SelectMany(r => r), p => Assert.True(p.X is >= 0 and <= 24 && p.Y is >= 0 and <= 24));
    }

    [Fact]
    public void An_unknown_icon_id_stops_the_start_with_a_clear_message()
    {
        var e = Assert.Throws<InvalidOperationException>(() => AppIcons.Check(StartAppHost.Options with { AppIcon = "nope" }));
        Assert.Contains("AppIcon \"nope\"", e.Message);
        Assert.Contains("BaseAppIcon", e.Message);
        AppIcons.Check(StartAppHost.Options with { AppIcon = "finance" });
        AppIcons.Check(StartAppHost.Options);
    }
}
