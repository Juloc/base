using System.Net;
using System.Reflection;
using System.Text.Json;
using Base.Web;
using StartApp;

namespace Base.Tests;

/// <summary>The icons of an app (decision 1173): the family's picture of its name, else drawn in the same look; every page names them, each address with the mark of its bytes; an unknown id stops the start.</summary>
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
    public async Task An_app_with_a_picture_serves_every_file_of_its_own_set_with_its_content_type()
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
    public async Task The_manifest_of_an_app_with_a_picture_lists_the_same_icons_as_before()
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

    private static string Stamp(byte[] data) => "?v=" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data))[..10];

    // the same head for an app with a picture and for one whose icons are drawn; on the page of a person and at the sign-in, which nobody has passed yet
    [Theory]
    [InlineData("finance")]
    [InlineData(null)]
    public async Task Every_page_names_the_icons_with_the_mark_of_their_bytes(string? set)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = set });
        var member = await kit.AddPersonAsync("mia", "member");
        foreach (var html in new[] { (await kit.VisitAsync("/items/new", member)).Html, (await kit.VisitAsync("/sign-in?local=1", null)).Html })
        {
            foreach (var (path, link) in new[]
            {
                ("/favicon.svg", "<link rel=\"icon\" type=\"image/svg+xml\" href=\"{0}\">"), ("/favicon-32.png", "<link rel=\"icon\" type=\"image/png\" sizes=\"32x32\" href=\"{0}\">"),
                ("/favicon.ico", "<link rel=\"icon\" sizes=\"48x48\" href=\"{0}\">"), ("/apple-touch-icon.png", "<link rel=\"apple-touch-icon\" href=\"{0}\">"),
            })
                Assert.Contains(string.Format(link, path + Stamp(await kit.Client.GetByteArrayAsync(path, TestContext.Current.CancellationToken))), html);
        }
    }

    // the bar over an installed app's window: a dark page stood under a white one, because only the manifest named a colour
    [Fact]
    public async Task The_bar_over_the_window_has_the_colour_of_the_page()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("mia", "member");
        var html = (await kit.VisitAsync("/items/new", member)).Html;
        var bars = System.Text.RegularExpressions.Regex.Matches(html, "<meta name=\"theme-color\" media=\"\\(prefers-color-scheme: (light|dark)\\)\" content=\"(#[0-9a-f]{6})\">");
        Assert.Equal(["light", "dark"], bars.Select(m => m.Groups[1].Value));
        Assert.Equal([Pwa.Hex(Pwa.PageColour(StartAppHost.Options, dark: false)), Pwa.Hex(Pwa.PageColour(StartAppHost.Options, dark: true))], bars.Select(m => m.Groups[2].Value));
        var m = JsonDocument.Parse(await kit.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)).RootElement;
        Assert.Equal(bars[0].Groups[2].Value, m.GetProperty("theme_color").GetString());
    }

    // a person who fixed dark sees a dark bar on a light device too: both lines have the colour of the fixed page
    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void A_fixed_scheme_fixes_the_bar(string scheme)
    {
        using var buffer = new Base.Ui.PooledBuffer(1024);
        var texts = new Base.Ui.TextCatalog(Base.Ui.Texts.Load(["de", "en"], typeof(Base.Ui.Page).Assembly)).For("en", null);
        var assets = new Base.Ui.Assets([typeof(Base.Ui.Page).Assembly], new Dictionary<string, byte[]>());
        Base.Ui.PageDocument.WriteHead(new Base.Ui.Html(buffer, texts), null, "x", null, texts, null, assets, new Base.Ui.PageUses(), icons: new("s", "p", "i", "a", "#fffffe", "#000001"), scheme: scheme);
        var html = System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(html, "content=\"" + (scheme == "dark" ? "#000001" : "#fffffe") + "\""));
        Assert.DoesNotContain(scheme == "dark" ? "#fffffe" : "#000001", html);
    }

    [Fact]
    public async Task An_app_without_a_picture_draws_every_file_and_keeps_its_symbol_in_the_menu()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("mia", "member");
        Assert.DoesNotContain("src=\"/icon.svg", (await kit.VisitAsync("/items/new", member)).Html);
        foreach (var path in Paths)
        {
            using var r = await kit.Client.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var data = await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            Assert.NotEqual(Own("finance", path), data);
            if (!path.EndsWith(".svg", StringComparison.Ordinal)) Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], data[..4]);       // a browser takes a PNG under the name .ico
        }
        // but for the marks of the pictures (decision 1092) the manifest of an app with a picture is byte for byte the one of an app without
        static string Plain(string manifest) => System.Text.RegularExpressions.Regex.Replace(manifest, @"\?v=[0-9a-f]{10}", "");
        await using var set = await StartAppKit.StartAsync(db, options: o => o with { AppIcon = "finance" });
        Assert.Equal(Plain(await kit.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)), Plain(await set.Client.GetStringAsync("/manifest.webmanifest", TestContext.Current.CancellationToken)));
        // the picture stands in the menu and at the sign-in as well, not only on the phone
        var other = await set.AddPersonAsync("max", "member");
        var mark = "<span class=\"btile\"><img src=\"/icon.svg" + Stamp(Own("finance", "/icon.svg")) + "\" alt=\"\"></span>";
        Assert.Contains(mark, (await set.VisitAsync("/items/new", other)).Html);
        Assert.Contains(mark, (await set.VisitAsync("/sign-in?local=1", null)).Html);
    }

    // a picture has all its files or it is only the one of a list (its icon.svg); a name in the table of names leads to a whole one
    [Fact]
    public void Every_set_is_whole_and_every_name_leads_to_one()
    {
        var home = Path.Combine(Repo.Root, "src/Base.Web/AppIcons");
        foreach (var dir in Directory.GetDirectories(home).Where(d => Directory.GetFiles(d).Length > 1))
            Assert.All(Paths, p => Assert.True(File.Exists(dir + p), $"{Path.GetFileName(dir)} has no {p[1..]}: node tools/icon-set.mjs {Path.GetFileName(dir)}"));
        var names = File.ReadAllLines(Path.Combine(home, "names.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' ')).ToArray();
        Assert.NotEmpty(names);
        Assert.All(names, n => { Assert.Equal(2, n.Length); Assert.Equal(n[0].ToLowerInvariant(), n[0]); Assert.True(File.Exists(Path.Combine(home, n[1], "icon-512.png")), n[1]); });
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
