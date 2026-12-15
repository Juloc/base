using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Base.Web;
using StartApp;

namespace Base.Tests;

/// <summary>The installable frame: the manifest and the icons are made by the base from <see cref="BaseAppOptions"/> (the worker of the pages is tested in <c>ContractPwaTests</c>, SEC-08).</summary>
public class PwaTests
{
    private static BaseAppOptions Options() => StartAppHost.Options;

    [Fact]
    public async Task The_manifest_says_base_dock_only_for_an_app_that_declared_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using (var plain = await StartAppKit.StartAsync(db))
            Assert.False(JsonDocument.Parse(await plain.Client.GetStringAsync("/manifest.webmanifest")).RootElement.TryGetProperty("base_dock", out _));
        await using var docked = await StartAppKit.StartAsync(db, options: o => o with { Dock = true, Embeddable = true });
        var m = JsonDocument.Parse(await docked.Client.GetStringAsync("/manifest.webmanifest")).RootElement;
        Assert.Equal(JsonValueKind.True, m.GetProperty("base_dock").ValueKind);
        Assert.Throws<InvalidOperationException>(() => Describe.Check(StartAppHost.Options with { Dock = true }));      // the pills go to the hub that frames the app
    }

    [Fact]
    public async Task The_manifest_is_served_from_the_options_and_names_installable_icons()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var c = kit.Client;
        var r = await c.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/manifest+json", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("no-cache", r.Headers.CacheControl!.ToString());
        var m = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(Options().Name, m.GetProperty("name").GetString());
        Assert.Equal(Options().Name, m.GetProperty("short_name").GetString());
        Assert.Equal("/", m.GetProperty("start_url").GetString());
        Assert.Equal("standalone", m.GetProperty("display").GetString());
        Assert.Matches("^#[0-9a-f]{6}$", m.GetProperty("theme_color").GetString()!);
        Assert.Matches("^#[0-9a-f]{6}$", m.GetProperty("background_color").GetString()!);
        Assert.Equal(Options().Icon, m.GetProperty("base_symbol").GetString());       // the app's own glyph name, for the themed icon of a desk (decision 468)
        var icons = m.GetProperty("icons").EnumerateArray().ToArray();
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "192x192" && i.GetProperty("type").GetString() == "image/png");
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "512x512" && i.GetProperty("purpose").GetString() == "any");
        Assert.Contains(icons, i => i.GetProperty("purpose").GetString() == "maskable");

        // every icon the manifest and the page name exists
        foreach (var src in icons.Select(i => i.GetProperty("src").GetString()!).Append("/apple-touch-icon.png"))
        {
            var icon = await c.GetAsync(src);
            Assert.Equal(HttpStatusCode.OK, icon.StatusCode);
            Assert.Equal(src.EndsWith(".svg") ? "image/svg+xml" : "image/png", icon.Content.Headers.ContentType!.MediaType);
        }

        // the browser asks again with the ETag and gets "not modified"
        var etag = r.Headers.ETag!.Tag;
        var again = new HttpRequestMessage(HttpMethod.Get, "/manifest.webmanifest");
        again.Headers.TryAddWithoutValidation("If-None-Match", etag);
        Assert.Equal(HttpStatusCode.NotModified, (await c.SendAsync(again)).StatusCode);
    }

    [Fact]
    public async Task A_file_of_the_same_name_in_the_apps_wwwroot_wins_over_the_made_one()
    {
        var root = Directory.CreateTempSubdirectory("base-webroot-");
        try
        {
            const string own = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1 1\"><!-- the app's own artwork --></svg>";
            File.WriteAllText(Path.Combine(root.FullName, "icon.svg"), own);
            File.WriteAllText(Path.Combine(root.FullName, "sw.js"), "// the app's own worker");
            await using var db = await TestDb.CreateAsync(migrate: false);
            await using var kit = await StartAppKit.StartAsync(db, webRoot: root.FullName);
            var c = kit.Client;
            Assert.Equal(own, await c.GetStringAsync("/icon.svg"));
            Assert.Equal("// the app's own worker", await c.GetStringAsync("/sw.js"));
            // what the app does not bring is still made by the base
            Assert.DoesNotContain("own artwork", await c.GetStringAsync("/icon-maskable.svg"));
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/manifest.webmanifest")).StatusCode);
        }
        finally { root.Delete(recursive: true); }
    }

    /// <summary>A PNG as 8-bit RGBA, decoded by libvips from a file (the loaders of a buffer are blocked in the process, FILE-06).</summary>
    private static (int Width, int Height, byte[] Rgba) Decode(byte[] png)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, png);
            using var image = NetVips.Image.NewFromFile(path);
            using var rgba = image.HasAlpha() ? image.Copy() : image.Bandjoin(255);
            Assert.Equal(4, rgba.Bands);
            return (image.Width, image.Height, rgba.WriteToMemory<byte>());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task The_png_icons_are_real_pictures_of_the_right_size_with_the_mark_drawn()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppGlyph = "mail" });
        var c = kit.Client;
        foreach (var (path, size) in new[] { ("/icon-192.png", 192), ("/icon-512.png", 512), ("/icon-maskable-512.png", 512), ("/icon-monochrome-512.png", 512), ("/apple-touch-icon.png", 180) })
        {
            var png = await c.GetByteArrayAsync(path);
            Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
            var (w, h, rgba) = Decode(png);
            Assert.Equal((size, size), (w, h));
            var colours = new HashSet<int>();
            for (var y = 0; y < size; y += 3) for (var x = 0; x < size; x += 3) colours.Add(BitConverter.ToInt32(rgba, (y * size + x) * 4));
            Assert.True(colours.Count > 3, $"{path} shows no mark");
            if (path.Contains("monochrome")) Assert.All(colours, v => Assert.Equal(0, v & 0xFFFFFF));       // one colour (black) on transparent: only the alpha varies
        }
        Assert.Contains("prefers-color-scheme:dark", await c.GetStringAsync("/icon.svg"));
        Assert.Contains("layer-glyph", await c.GetStringAsync("/icon-maskable.svg"));
        Assert.DoesNotContain("<text", await c.GetStringAsync("/icon.svg"));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/favicon.ico")).StatusCode);
    }

    [Fact]
    public async Task The_manifest_lists_any_maskable_and_monochrome_icons_and_names_the_hue_and_the_glyph()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using (var kit = await StartAppKit.StartAsync(db, options: o => o with { AppGlyph = "todo", IconHue = 200, AccentHue = 10, AccentColor = null }))
        {
            var m = JsonDocument.Parse(await kit.Client.GetStringAsync("/manifest.webmanifest")).RootElement;
            var icons = m.GetProperty("icons").EnumerateArray().ToArray();
            foreach (var purpose in new[] { "any", "maskable", "monochrome" }) Assert.Contains(icons, i => i.GetProperty("purpose").GetString() == purpose);
            Assert.Equal(200, m.GetProperty("base_hue").GetInt32());                         // the icon's own hue wins, the accent does not colour an icon with a glyph
            Assert.Equal("todo", m.GetProperty("base_glyph").GetString());
        }
        await using var unknown = await StartAppKit.StartAsync(db, options: o => o with { AppGlyph = "no-such-glyph" });
        var u = JsonDocument.Parse(await unknown.Client.GetStringAsync("/manifest.webmanifest")).RootElement;
        Assert.True(u.TryGetProperty("base_hue", out _));
        await using var plain = await StartAppKit.StartAsync(db, options: o => o with { AppGlyph = "todo", IconHue = null, AccentHue = 10, AccentColor = null });
        Assert.Equal(Base.Ui.AppGlyphs.DefaultHue("todo"), JsonDocument.Parse(await plain.Client.GetStringAsync("/manifest.webmanifest")).RootElement.GetProperty("base_hue").GetInt32());
        Assert.False(u.TryGetProperty("base_glyph", out _));                               // an id the file does not have is not announced
    }

    [Fact]
    public async Task The_maskable_icon_keeps_its_object_inside_the_safe_circle_on_a_full_bleed_background()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppGlyph = "calendar" });
        var (size, _, rgba) = Decode(await kit.Client.GetByteArrayAsync("/icon-maskable-512.png"));
        const int size512 = 512;
        Assert.Equal(size512, size);
        foreach (var (x, y) in new[] { (0, 0), (size - 1, 0), (0, size - 1), (size - 1, size - 1) })
        {
            var o = (y * size + x) * 4;
            Assert.Equal(255, rgba[o + 3]);                                                // the corners are filled: the phone cuts its own shape
            Assert.False(rgba[o] > 250 && rgba[o + 1] > 250 && rgba[o + 2] > 250);          // and are the tint, not the white card
        }
        // outside the safe circle there is only the coloured surface: nothing as light as the object's body (the tile never gets lighter than this)
        var inside = 0;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var o = (y * size + x) * 4;
                if (Math.Min(rgba[o], Math.Min(rgba[o + 1], rgba[o + 2])) < 240) continue;
                var d = Math.Sqrt((x + 0.5 - size / 2.0) * (x + 0.5 - size / 2.0) + (y + 0.5 - size / 2.0) * (y + 0.5 - size / 2.0));
                Assert.True(d <= size * 0.4, $"a light pixel at {x},{y} is outside the safe circle");
                inside++;
            }
        Assert.True(inside > 1000, "the object is drawn");
    }

    [Fact]
    public void An_unknown_glyph_draws_the_outline_icon_instead_and_every_glyph_has_its_own_drawing()
    {
        var outline = Base.Ui.AppIconArt.Svg(250, null, Base.Ui.IconVariant.Any, "cpu");
        Assert.Equal(outline, Base.Ui.AppIconArt.Svg(250, "no-such-glyph", Base.Ui.IconVariant.Any, "cpu"));
        Assert.Contains("stroke-width=\"2.3\"", outline);                                    // the outline icon of the kit on the card
        Assert.Contains(Base.Ui.IconSprite.Glyph("cpu")![..20], outline);
        Assert.Contains("layer-glyph", outline);
        Assert.DoesNotContain("<text", outline);
        var seen = new HashSet<string> { outline };
        foreach (var id in Base.Ui.AppGlyphs.Ids)
        {
            var svg = Base.Ui.AppIconArt.Svg(250, id);
            Assert.True(seen.Add(svg), id);
            foreach (var variant in new[] { Base.Ui.IconVariant.Maskable, Base.Ui.IconVariant.Monochrome, Base.Ui.IconVariant.Dark }) Assert.StartsWith("<svg", Base.Ui.AppIconArt.Svg(250, id, variant));
        }
        Assert.Equal(33, Base.Ui.AppGlyphs.Ids.Count);
    }

    [Fact]
    public void The_colours_come_from_the_accent_and_the_text_on_it_is_black_or_white()
    {
        var violet = Pwa.Colours(Options() with { AccentHue = 299 });
        Assert.Equal((1.0, 1.0, 1.0), violet.On);                                         // a dark violet takes white
        var cyan = Pwa.Colours(Options() with { AccentColor = "#00e5ff" });
        Assert.Equal("#00e5ff", Pwa.Hex(cyan.Fill));
        Assert.Equal((0.0, 0.0, 0.0), cyan.On);                                           // a light colour takes black
        // the page colour is a near white of the same hue
        var (_, _, page) = cyan;
        Assert.True(page.R > 0.9 && page.G > 0.9 && page.B > 0.9);
        Assert.True(page.R < page.B);                                                    // tinted towards cyan, not red
        // the conversion round-trips a known colour: oklch(0.7 0.1 150) is a calm green
        var green = Pwa.FromOklch(0.7, 0.1, 150);
        Assert.True(green.G > green.R && green.G > green.B);
    }

    [Fact]
    public void A_short_name_fits_under_an_icon_and_the_options_are_checked_at_start()
    {
        Assert.Equal("Caddy", Pwa.ShortName("Caddy"));
        Assert.Equal("Proxy", Pwa.ShortName("Proxy Manager Deluxe"));
        Assert.Equal("Supercalifra", Pwa.ShortName("Supercalifragilistic"));
        Assert.Throws<InvalidOperationException>(() => Pwa.Check(Options() with { AccentColor = "cyan" }));
        Pwa.Check(Options() with { AccentColor = "#00E5FF" });
    }

    [Fact]
    public void Glyph_paths_are_flattened_with_lines_curves_and_arcs()
    {
        var square = Raster.Flatten("M2 2h10v10H2z").Single();
        Assert.Equal([(2.0, 2.0), (12.0, 2.0), (12.0, 12.0), (2.0, 12.0), (2.0, 2.0)], square);
        var arc = Raster.Flatten("M0 12a12 12 0 0 1 24 0").Single();                    // half a circle: its middle point is at the top
        Assert.Equal(0, arc[0].X, 3);
        Assert.Equal(24, arc[^1].X, 3);
        Assert.Contains(arc, p => Math.Abs(p.X - 12) < 0.5 && Math.Abs(p.Y) < 0.5);
        Assert.NotEmpty(Raster.Flatten("M4 4c0 8 8 8 8 0s8-8 8 0"));
    }
}
