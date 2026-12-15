using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Base.Ui;

/// <summary>Which form of the app icon to draw (<see cref="AppIconArt.Svg(double, string?, IconVariant, string?, double, bool)"/>).</summary>
public enum IconVariant
{
    /// <summary>The icon on its own: a squircle tile with three layers, soft shadows, transparent corners.</summary>
    Any,
    /// <summary>Full-bleed background, everything inside the safe circle (80 percent of the side): the phone cuts its own shape.</summary>
    Maskable,
    /// <summary>The glyph as one colour (black) on transparent, for the themed icons of a phone.</summary>
    Monochrome,
    /// <summary>A deeper, darker gradient of the same hue, for a dark surface.</summary>
    Dark,
}

/// <summary>
/// The icon of an app (decision 760, the owner's reference of 15 December 2026): ONE layered drawing made in code from a hue (or a colour <c>#rrggbb</c>) and a glyph id of <see cref="AppGlyphs"/>: soft 3D, a squircle tile with a pastel
/// gradient of the hue and three layers (the outer glow tile, the inner raised plate, the white glyph card with a coloured symbol), matte, soft shadows, no text. The layers are separate groups with the classes <c>layer-glow</c>,
/// <c>layer-plate</c>, <c>layer-card</c> and <c>layer-glyph</c> so the stylesheet can move them (a light depth movement on hover and focus, <c>kit.css</c>). The picture is 128 units square; a glyph sits on the card at 1:1 on its 64 unit grid.
/// The base serves the forms as files and in the manifest (<c>Pwa</c>) and the desk draws the compact form inline (<see cref="Inline"/>). An unknown or no glyph draws the app's outline icon on the card instead.
/// </summary>
public static class AppIconArt
{
    /// <summary>The hue (0 to 359) an app announces: that of its colour <c>#rrggbb</c> when it names one, else its hue.</summary>
    public static int HueOf(string? color, int hue) =>
        color is { } c ? (int)Math.Round(Oklch.To(Oklch.Parse(c)).H) % 360 : ((hue % 360) + 360) % 360;

    private sealed record Palette(string G0, string G1, string P0, string P1, string C0, string C1, string P, string D, string M, string L, string Shadow);

    private static Palette Colours(double hue, double cs, bool dark)
    {
        string H(double l, double c) => Oklch.Hex(Oklch.From(l, c * cs, hue));
        var (p, d, m, l) = (H(0.60, 0.15), H(0.47, 0.13), H(0.82, 0.09), H(0.925, 0.05));
        return dark
            ? new Palette(H(0.50, 0.085), H(0.34, 0.10), H(0.56, 0.13), H(0.42, 0.13), H(0.97, 0.01), H(0.90, 0.02), p, d, m, l, "#000000")
            : new Palette(H(0.975, 0.03), H(0.90, 0.075), H(0.87, 0.105), H(0.72, 0.15), "#ffffff", H(0.95, 0.012), p, d, m, l, H(0.40, 0.12));
    }

    private static string Accent(char c) => c switch { 'w' => "#ffffff", 'g' => "#3dbb85", 'r' => "#f2706b", 'y' => "#f6b73c", 'b' => "#5c8df0", _ => "#000000" };

    /// <summary>Writes the colours of a glyph: <c>@p</c> and the others become the palette's, or all become <paramref name="one"/> when it is given.</summary>
    private static string Paint(string parts, Palette pal, string? one)
    {
        if (parts.Length == 0 || !parts.Contains('@')) return parts;
        var b = new StringBuilder(parts.Length);
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i] != '@' || i + 1 >= parts.Length) { b.Append(parts[i]); continue; }
            var c = parts[++i];
            b.Append(one ?? c switch { 'p' => pal.P, 'd' => pal.D, 'm' => pal.M, 'l' => pal.L, _ => Accent(c) });
        }
        return b.ToString();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A squircle (a rounded square whose curve leaves the edge gently) of side <paramref name="s"/> at (x, y).</summary>
    private static string Squircle(double x, double y, double s)
    {
        double e = s * 0.31, k = 0.74 * e, r = x + s, b = y + s;
        return $"M{F(x + e)} {F(y)}H{F(r - e)}C{F(r - e + k)} {F(y)} {F(r)} {F(y + e - k)} {F(r)} {F(y + e)}V{F(b - e)}C{F(r)} {F(b - e + k)} {F(r - e + k)} {F(b)} {F(r - e)} {F(b)}"
             + $"H{F(x + e)}C{F(x + e - k)} {F(b)} {F(x)} {F(b - e + k)} {F(x)} {F(b - e)}V{F(y + e)}C{F(x)} {F(y + e - k)} {F(x + e - k)} {F(y)} {F(x + e)} {F(y)}Z";
    }

    /// <summary>What an app without a glyph of this file draws: its outline icon of the kit (a 24 unit grid) on the card, in the colour of the hue.</summary>
    private static AppGlyphs.Glyph Outline(string? icon)
    {
        var parts = IconSprite.Glyph(icon is not null && IconSprite.Has(icon) ? icon : "grid") ?? "<circle cx=\"12\" cy=\"12\" r=\"7\"/>";
        parts = parts.Replace(" class=\"d\"", " fill=\"@p\" stroke=\"none\"", StringComparison.Ordinal);
        return new AppGlyphs.Glyph("", "", $"<g transform=\"translate(14 14) scale(1.5)\" fill=\"none\" stroke=\"@p\" stroke-width=\"2.4\" stroke-linecap=\"round\" stroke-linejoin=\"round\">{parts}</g>");
    }

    private static string Key(string text)
    {
        uint h = 2166136261;
        foreach (var c in text) h = (h ^ c) * 16777619;
        return "ia" + h.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>The icon of a colour <c>#rrggbb</c>: its hue, and its chroma kept in a gentle range (a grey stays quiet).</summary>
    public static string Svg(string color, string? glyph, IconVariant variant = IconVariant.Any, string? fallbackIcon = null, bool withDarkScheme = false)
    {
        var (_, c, h) = Oklch.To(Oklch.Parse(color));
        return Svg(h, glyph, variant, fallbackIcon, Math.Clamp(c / 0.14, 0.3, 1.15), withDarkScheme);
    }

    /// <summary>
    /// The layered icon as a standalone SVG document of the given form. <paramref name="chroma"/> scales the colourfulness (1 for a hue; <see cref="Svg(string, string?, IconVariant, string?, bool)"/> derives it from a colour).
    /// <paramref name="withDarkScheme"/> adds a <c>prefers-color-scheme: dark</c> block that swaps in the deeper gradient (the served <c>/icon.svg</c>).
    /// </summary>
    public static string Svg(double hue, string? glyph, IconVariant variant = IconVariant.Any, string? fallbackIcon = null, double chroma = 1, bool withDarkScheme = false) =>
        Build(hue, glyph, variant, fallbackIcon, chroma, withDarkScheme, compact: false);

    private static string Build(double hue, string? glyph, IconVariant variant, string? fallbackIcon, double cs, bool withDark, bool compact, string? groupId = null)
    {
        hue = ((hue % 360) + 360) % 360;
        if (!AppGlyphs.Has(glyph)) glyph = null;                                   // an unknown id is no glyph: the outline icon
        var g = AppGlyphs.Get(glyph) ?? Outline(fallbackIcon);
        var dark = variant == IconVariant.Dark;
        var pal = Colours(hue, cs, dark);
        var k = groupId ?? Key($"{F(hue)}|{F(cs)}|{glyph}|{(glyph is null ? fallbackIcon : "")}|{variant}|{withDark}|{compact}");
        var b = new StringBuilder(compact ? 1800 : 5200);
        if (groupId is null)
        {
            b.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 128 128\"");
            if (compact) b.Append(" class=\"ico-art\" aria-hidden=\"true\" focusable=\"false\"");
            b.Append('>');
        }

        if (variant == IconVariant.Monochrome)
        {
            const string mono = "#000000";
            b.Append($"<defs><mask id=\"{k}m\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"64\" height=\"64\"><rect width=\"64\" height=\"64\" fill=\"#fff\"/>{Paint(g.Mark, pal, mono)}</mask></defs>");
            b.Append("<g class=\"layer-glyph\" transform=\"translate(19.2 19.2) scale(1.4)\">");
            if (g.Back.Length > 0) b.Append($"<g mask=\"url(#{k}m)\">{Paint(g.Back, pal, mono)}</g>");
            b.Append(Paint(g.Free, pal, mono)).Append("</g></svg>");
            return b.ToString();
        }

        b.Append("<defs>");
        if (withDark) b.Append("<style>@media (prefers-color-scheme:dark){").Append(DarkRules()).Append("}</style>");
        Gradient(b, k + "g", "a", pal.G0, pal.G1, 0.2, 0, 0.8, 1);
        Gradient(b, k + "p", "b", pal.P0, pal.P1, 0.3, 0, 0.7, 1);
        if (!compact) Gradient(b, k + "c", "c", pal.C0, pal.C1, 0.5, 0, 0.5, 1);
        if (!compact)
            foreach (var (id, sd) in new[] { ("a", 4.0), ("b", 3.0), ("c", 2.2) })
                b.Append($"<filter id=\"{k}{id}\" x=\"-25%\" y=\"-25%\" width=\"150%\" height=\"150%\"><feGaussianBlur stdDeviation=\"{F(sd)}\"/></filter>");
        b.Append("</defs>");
        if (groupId is not null) b.Append($"<g id=\"{groupId}\">");

        var maskable = variant == IconVariant.Maskable;
        if (maskable) b.Append($"<rect class=\"layer-glow\" width=\"128\" height=\"128\" fill=\"url(#{k}g)\"/><g transform=\"translate(64 64) scale(.8) translate(-64 -64)\">");
        else
        {
            b.Append("<g class=\"layer-glow\">");
            if (!compact) b.Append($"<path d=\"{Squircle(6, 6, 116)}\" fill=\"{pal.Shadow}\" fill-opacity=\"{(dark ? ".5" : ".24")}\" transform=\"translate(0 4)\" filter=\"url(#{k}a)\"/>");
            b.Append($"<path d=\"{Squircle(6, 6, 116)}\" fill=\"url(#{k}g)\"/>");
            if (!compact) b.Append($"<path d=\"{Squircle(6.8, 6.8, 114.4)}\" fill=\"none\" stroke=\"#fff\" stroke-opacity=\"{(dark ? ".18" : ".6")}\" stroke-width=\"1.6\"/>");
            b.Append("</g>");
        }

        b.Append("<g class=\"layer-plate\">");
        if (!compact) b.Append($"<path d=\"{Squircle(21, 21, 86)}\" fill=\"{pal.Shadow}\" fill-opacity=\"{(dark ? ".5" : ".3")}\" transform=\"translate(0 3.5)\" filter=\"url(#{k}b)\"/>");
        b.Append($"<path d=\"{Squircle(21, 21, 86)}\" fill=\"url(#{k}p)\"/>");
        if (!compact) b.Append($"<path d=\"{Squircle(21.8, 21.8, 84.4)}\" fill=\"none\" stroke=\"#fff\" stroke-opacity=\"{(dark ? ".16" : ".4")}\" stroke-width=\"1.6\"/>");
        b.Append("</g><g class=\"layer-card\">");
        if (!compact) b.Append($"<path d=\"{Squircle(32, 32, 64)}\" fill=\"{pal.Shadow}\" fill-opacity=\"{(dark ? ".5" : ".26")}\" transform=\"translate(0 2.6)\" filter=\"url(#{k}c)\"/>");
        b.Append($"<path d=\"{Squircle(32, 32, 64)}\" fill=\"{(compact ? "#fff" : $"url(#{k}c)")}\"/>");
        b.Append("</g><g class=\"layer-glyph\" transform=\"translate(32 32)\">");
        b.Append(Paint(g.Back, pal, null)).Append(Paint(g.Mark, pal, null)).Append(Paint(g.Free, pal, null));
        b.Append("</g>");
        if (maskable) b.Append("</g>");
        b.Append(groupId is null ? "</svg>" : "</g>");
        return b.ToString();

        string DarkRules()
        {
            var d = Colours(hue, cs, true);
            return $".a0{{stop-color:{d.G0}}}.a1{{stop-color:{d.G1}}}.b0{{stop-color:{d.P0}}}.b1{{stop-color:{d.P1}}}.c0{{stop-color:{d.C0}}}.c1{{stop-color:{d.C1}}}";
        }
    }

    private static void Gradient(StringBuilder b, string id, string cls, string c0, string c1, double x1, double y1, double x2, double y2) =>
        b.Append($"<linearGradient id=\"{id}\" x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\"><stop class=\"{cls}0\" offset=\"0\" stop-color=\"{c0}\"/><stop class=\"{cls}1\" offset=\"1\" stop-color=\"{c1}\"/></linearGradient>");

    /// <summary>
    /// The definition of one icon for a page that draws it many times (decision 760): its gradients and ONE group with the id <paramref name="id"/>, to stand once in a hidden <c>svg</c> of the page; every tile then only says <c>use href="#id"</c>.
    /// </summary>
    public static string Definition(string id, int hue, string? glyph, string? fallbackIcon) => Build(hue, glyph, IconVariant.Any, fallbackIcon, 1, false, compact: true, groupId: id);

    /// <summary>The id a page's definition of this icon has (the same icon, the same id), and the hue and glyph it names are checked by <see cref="Definition"/>.</summary>
    public static string DefinitionId(int hue, string? glyph, string? fallbackIcon) =>
        "ia-" + hue.ToString(CultureInfo.InvariantCulture) + "-" + (AppGlyphs.Has(glyph) ? glyph : "o-" + (fallbackIcon is not null && IconSprite.Has(fallbackIcon) ? fallbackIcon : "grid"));

    private static readonly ConcurrentDictionary<string, byte[]> Made = new(StringComparer.Ordinal);
    private const int MaxMade = 512;

    /// <summary>
    /// The compact form the desk draws inline (decision 760): the same three layers, without the shadows and highlights (the stylesheet gives them as <c>drop-shadow</c> on the layers, so the page stays small), no style attribute and no
    /// style element (SEC-02), colours as attributes. UTF-8 bytes, made once per (hue, glyph, outline icon) and kept (at most 512 kept).
    /// </summary>
    public static byte[] Inline(int hue, string? glyph, string? fallbackIcon)
    {
        var known = AppGlyphs.Has(glyph);
        var cacheKey = $"{hue}|{(known ? glyph : "")}|{(known ? "" : fallbackIcon)}";
        if (Made.TryGetValue(cacheKey, out var kept)) return kept;
        var bytes = Encoding.UTF8.GetBytes(Build(hue, glyph, IconVariant.Any, fallbackIcon, 1, false, compact: true));
        if (Made.Count < MaxMade) Made[cacheKey] = bytes;
        return bytes;
    }
}
