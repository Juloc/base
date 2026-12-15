using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Base.Ui;

/// <summary>Which form of the app icon to draw (<see cref="AppIconArt.Svg(double, string?, IconVariant, string?, double, bool)"/>).</summary>
public enum IconVariant
{
    /// <summary>The icon on its own: one coloured squircle tile with a soft glow edge and the object on it, transparent corners.</summary>
    Any,
    /// <summary>Full-bleed coloured surface, the object large in the middle inside the safe circle (80 percent of the side): the phone cuts its own shape.</summary>
    Maskable,
    /// <summary>The glyph as one colour (black) on transparent, for the themed icons of a phone.</summary>
    Monochrome,
    /// <summary>A deeper, darker tile of the same hue, for a dark surface.</summary>
    Dark,
}

/// <summary>
/// The icon of an app (decision 760, the owner's reference of 15 December 2026, changed after his feedback the same day): ONE drawing made in code from a hue (or a colour <c>#rrggbb</c>) and a glyph id of <see cref="AppGlyphs"/>: ONE coloured squircle
/// tile whose gradient turns pale at the edge (the glow), and on it the glyph as a 3D object that fills about 70 percent of the tile, lit softly from above with a light shadow below; matte, no text. The layers are separate groups with the classes
/// <c>layer-glow</c> (the tile), <c>layer-shadow</c> (the object's shadow), <c>layer-glyph</c> (the object) and <c>layer-light</c> (its light and shade) so the stylesheet can move them (a light depth movement on hover and focus, <c>kit.css</c>).
/// The picture is 128 units square; a glyph is drawn on its 64 unit grid at 1.5 times. The base serves the forms as files and in the manifest (<c>Pwa</c>) and the desk draws the compact form inline (<see cref="Inline"/>).
/// An unknown or no glyph draws the app's outline icon, white, as the object instead.
/// </summary>
public static class AppIconArt
{
    /// <summary>The hue (0 to 359) an app announces: that of its colour <c>#rrggbb</c> when it names one, else its hue.</summary>
    public static int HueOf(string? color, int hue) =>
        color is { } c ? (int)Math.Round(Oklch.To(Oklch.Parse(c)).H) % 360 : ((hue % 360) + 360) % 360;

    private sealed record Palette(string G0, string G1, string G2, string P, string D, string M, string L, string Shadow, string Shade);

    private static Palette Colours(double hue, double cs, bool dark)
    {
        string H(double l, double c) => Oklch.Hex(Oklch.From(l, c * cs, hue));
        // a yellow or olive tile turns muddy at the same lightness as the others: lighter and less chroma around hue 60 to 125
        var yellow = Math.Max(0, 1 - Math.Abs(hue - 92) / 40);
        string T(double l, double c) => Oklch.Hex(Oklch.From(l + 0.08 * yellow, c * cs * (1 - 0.3 * yellow), hue));
        var (p, d, m, l) = (H(0.58, 0.15), H(0.45, 0.13), H(0.90, 0.06), H(0.975, 0.018));
        return dark
            ? new Palette(H(0.46, 0.13), H(0.38, 0.12), H(0.30, 0.08), p, d, m, l, "#000000", H(0.5, 0.12))
            : new Palette(T(0.76, 0.14), T(0.80, 0.115), T(0.91, 0.05), p, d, m, l, H(0.40, 0.12), H(0.55, 0.12));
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

    /// <summary>What an app without a glyph of this file draws: its outline icon of the kit (a 24 unit grid), white, as the object.</summary>
    private static AppGlyphs.Glyph Outline(string? icon)
    {
        var parts = IconSprite.Glyph(icon is not null && IconSprite.Has(icon) ? icon : "grid") ?? "<circle cx=\"12\" cy=\"12\" r=\"7\"/>";
        parts = parts.Replace(" class=\"d\"", " fill=\"@w\" stroke=\"none\"", StringComparison.Ordinal);
        return new AppGlyphs.Glyph("", "", $"<g transform=\"translate(9 9) scale(2.1)\" fill=\"none\" stroke=\"@w\" stroke-width=\"2.3\" stroke-linecap=\"round\" stroke-linejoin=\"round\">{parts}</g>");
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
    /// The icon as a standalone SVG document of the given form. <paramref name="chroma"/> scales the colourfulness (1 for a hue; <see cref="Svg(string, string?, IconVariant, string?, bool)"/> derives it from a colour).
    /// <paramref name="withDarkScheme"/> adds a <c>prefers-color-scheme: dark</c> block that swaps in the deeper tile (the served <c>/icon.svg</c>).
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
        var b = new StringBuilder(compact ? 2600 : 6000);
        if (groupId is null)
        {
            b.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 128 128\"");
            if (compact) b.Append(" class=\"ico-art\" aria-hidden=\"true\" focusable=\"false\"");
            b.Append('>');
        }

        // the object sits on the 64 grid at 1.5 times (1.4 in a mask, where it fills the safe circle, and in the one-colour icon)
        var scale = variant is IconVariant.Maskable or IconVariant.Monochrome ? 1.4 : 1.5;
        var at = 64 - 32 * scale;
        var place = $"transform=\"translate({F(at)} {F(at)}) scale({F(scale)})\"";

        if (variant == IconVariant.Monochrome)
        {
            const string mono = "#000000";
            b.Append($"<defs><mask id=\"{k}m\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"64\" height=\"64\"><rect width=\"64\" height=\"64\" fill=\"#fff\"/>{Paint(g.Mark, pal, mono)}</mask></defs>");
            b.Append($"<g class=\"layer-glyph\" {place}>");
            if (g.Back.Length > 0) b.Append($"<g mask=\"url(#{k}m)\">{Paint(g.Back, pal, mono)}</g>");
            b.Append(Paint(g.Free, pal, mono)).Append("</g></svg>");
            return b.ToString();
        }

        b.Append("<defs>");
        if (withDark) b.Append("<style>@media (prefers-color-scheme:dark){").Append(DarkRules()).Append("}</style>");
        b.Append($"<radialGradient id=\"{k}g\" cx=\".42\" cy=\".36\" r=\".78\"><stop class=\"a0\" offset=\"0\" stop-color=\"{pal.G0}\"/><stop class=\"a1\" offset=\".62\" stop-color=\"{pal.G1}\"/><stop class=\"a2\" offset=\"1\" stop-color=\"{pal.G2}\"/></radialGradient>");
        // light from above and shade below, over the object only (userSpaceOnUse: one light across the whole glyph, not one per part)
        b.Append($"<linearGradient id=\"{k}h\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"6\" x2=\"0\" y2=\"58\"><stop offset=\"0\" stop-color=\"#fff\" stop-opacity=\".42\"/><stop offset=\".4\" stop-color=\"#fff\" stop-opacity=\"0\"/><stop offset=\".6\" stop-color=\"{pal.Shade}\" stop-opacity=\"0\"/><stop offset=\"1\" stop-color=\"{pal.Shade}\" stop-opacity=\".26\"/></linearGradient>");
        if (!compact)
            foreach (var (id, sd) in new[] { ("a", 4.0), ("b", 2.2) })
                b.Append($"<filter id=\"{k}{id}\" x=\"-25%\" y=\"-25%\" width=\"150%\" height=\"150%\"><feGaussianBlur stdDeviation=\"{F(sd)}\"/></filter>");
        b.Append("</defs>");
        if (groupId is not null) b.Append($"<g id=\"{groupId}\">");

        // the tile: one squircle (a full-bleed square in a mask) whose gradient turns pale at the edge
        if (variant == IconVariant.Maskable) b.Append($"<rect class=\"layer-glow\" width=\"128\" height=\"128\" fill=\"url(#{k}g)\"/>");
        else
        {
            b.Append("<g class=\"layer-glow\">");
            if (!compact) b.Append($"<path d=\"{Squircle(6, 6, 116)}\" fill=\"{pal.Shadow}\" fill-opacity=\"{(dark ? ".5" : ".22")}\" transform=\"translate(0 4)\" filter=\"url(#{k}a)\"/>");
            b.Append($"<path d=\"{Squircle(6, 6, 116)}\" fill=\"url(#{k}g)\"/>");
            if (!compact) b.Append($"<path d=\"{Squircle(7, 7, 114)}\" fill=\"none\" stroke=\"#fff\" stroke-opacity=\"{(dark ? ".16" : ".55")}\" stroke-width=\"2\"/>");
            b.Append("</g>");
        }

        // the object's shadow (the compact form leaves it to the stylesheet's drop-shadow), the object, its light
        if (!compact)
            b.Append($"<g class=\"layer-shadow\" {place}><g opacity=\"{(dark ? ".55" : ".32")}\" filter=\"url(#{k}b)\" transform=\"translate(0 3)\">{Paint(g.Back, pal, pal.Shadow)}{Paint(g.Free, pal, pal.Shadow)}</g></g>");
        b.Append($"<g class=\"layer-glyph\" {place}>{Paint(g.Back, pal, null)}{Paint(g.Mark, pal, null)}{Paint(g.Free, pal, null)}</g>");
        b.Append($"<g class=\"layer-light\" {place}>{Paint(g.Back, pal, $"url(#{k}h)")}{Paint(g.Free, pal, $"url(#{k}h)")}</g>");
        b.Append(groupId is null ? "</svg>" : "</g>");
        return b.ToString();

        string DarkRules()
        {
            var d = Colours(hue, cs, true);
            return $".a0{{stop-color:{d.G0}}}.a1{{stop-color:{d.G1}}}.a2{{stop-color:{d.G2}}}";
        }
    }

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
