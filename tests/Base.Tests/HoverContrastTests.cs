namespace Base.Tests;

/// <summary>
/// Under the mouse (decision 1037) a key answers clearly and its words stay readable, with the violet of the look and with accents unlike it: a near black one (near white in the dark, as an app with a neutral accent sets it),
/// a pale blue and a warm orange. Words are at least 4.5:1 on every hovered ground; "clearly" is a number: the distance in OKLab between the resting and the hovered fill is at least 70 % of what the violet gives for the same kind of key.
/// Only the new grounds are looked at (the contrast checks of the tokens at rest were removed on the owner's word, decision 70).
/// The colours are those of tokens.css, each asserted to still be written there; the mixes are worked out as a browser does (in oklab, composited in sRGB).
/// </summary>
public class HoverContrastTests
{
    private readonly record struct Lab(double L, double A, double B)
    {
        public double C => Math.Sqrt(A * A + B * B);
        public double H => Math.Atan2(B, A) * 180 / Math.PI;
    }

    private static Lab Lch(double l, double c, double h) => new(l, c * Math.Cos(h * Math.PI / 180), c * Math.Sin(h * Math.PI / 180));
    private static Lab Mix(Lab a, double share, Lab b) => new(a.L * share + b.L * (1 - share), a.A * share + b.A * (1 - share), a.B * share + b.B * (1 - share));
    private static double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    private static Lab OfSrgb(double[] c)
    {
        double r = Lin(c[0]), g = Lin(c[1]), b = Lin(c[2]);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return new(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    private static Lab Hex(string hex) => OfSrgb([Convert.ToInt32(hex[1..3], 16) / 255.0, Convert.ToInt32(hex[3..5], 16) / 255.0, Convert.ToInt32(hex[5..7], 16) / 255.0]);

    private static double[] Srgb(Lab c)
    {
        double l = Math.Pow(c.L + 0.3963377774 * c.A + 0.2158037573 * c.B, 3), m = Math.Pow(c.L - 0.1055613458 * c.A - 0.0638541728 * c.B, 3), s = Math.Pow(c.L - 0.0894841775 * c.A - 1.2914855480 * c.B, 3);
        double[] linear = [4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s, -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s];
        return [.. linear.Select(v => Math.Clamp(v, 0, 1)).Select(v => v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055)];
    }

    private static double Luminance(double[] c) => 0.2126 * Lin(c[0]) + 0.7152 * Lin(c[1]) + 0.0722 * Lin(c[2]);

    private static double Contrast(double[] a, double[] b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Distance(double[] a, double[] b)
    {
        Lab x = OfSrgb(a), y = OfSrgb(b);
        return Math.Sqrt(Math.Pow(x.L - y.L, 2) + Math.Pow(x.A - y.A, 2) + Math.Pow(x.B - y.B, 2));
    }

    private static double[] Over(double[] top, double alpha, double[] under) => [.. top.Zip(under, (t, u) => alpha * t + (1 - alpha) * u)];

    private sealed record Key(string Kind, double[] Rest, double[] Hover, double[] Word);

    private static readonly string[][] Accents =
    [
        ["violet", "", ""],
        ["near black", "#1f1f1f", "#e8e8e8"],
        ["pale blue", "#89cff0", "#89cff0"],
        ["orange", "#f28c28", "#f28c28"],
    ];

    /// <summary>Every kind of key with this accent: its resting fill, its fill under the mouse and the word that stands on that.</summary>
    private static List<Key> Keys(string[] accentName, bool dark)
    {
        var from = accentName[dark ? 2 : 1];
        var source = from.Length == 0 ? Lch(0.55, 0.25, 286) : Hex(from);
        double c = source.C, hue = source.H;
        var neutral = c < 0.02;
        var lightness = neutral ? (dark ? Math.Max(source.L, 1.17 - source.L) : Math.Min(source.L, 1.17 - source.L)) : (dark ? Math.Max(source.L, 0.7) : Math.Min(source.L, 0.8));
        var accent = Lch(lightness, c, hue);
        var accentInk = Lch(neutral ? lightness : dark ? 0.82 : 0.49, Math.Min(c, dark ? 0.12 : 0.14), hue);
        var tint = Lch(dark ? 0.7 : 0.55, c, hue);
        var surface = dark ? Lch(0.185, Math.Min(c, 0.016), hue) : Lch(1, 0, 0);
        var btn = dark ? Lch(0.33, 0, 0) : surface;
        var row = dark ? Lch(0.36, 0, 0) : surface;
        var text = dark ? Lch(0.97, Math.Min(c, 0.008), hue) : Lch(0.18, Math.Min(c, 0.03), hue);
        var danger = dark ? Lch(0.72, 0.2, 27) : Lch(0.57, 0.24, 27);
        var onDanger = dark ? Lch(0.2, 0.05, 27) : Lch(0.99, 0.01, 27);
        var onAccent = Luminance(Srgb(accent)) < 0.1795 ? Lch(1, 0, 0) : Lch(0, 0, 0);
        Lab Shade(Lab own) => own.L < (dark ? 0.78 : 0.45) ? Lch(1, 0, 0) : Lch(0, 0, 0);
        var keys = new List<Key>();
        void Add(string kind, Lab rest, Lab hover, Lab word) => keys.Add(new(kind, Srgb(rest), Srgb(hover), Srgb(word)));
        Add("white key", btn, Mix(tint, 0.1, btn), text);
        Add("row", row, Mix(tint, 0.1, row), text);
        Add("accent key", accent, Mix(Shade(accent), 0.09, accent), onAccent);
        Add("red key", danger, Mix(Shade(danger), 0.09, danger), onDanger);
        Add("white key, red word", btn, Mix(danger, 0.1, btn), Mix(danger, 0.8, text));

        // tinted keys and chips: a soft ground of a tone, its own word colour, 12 % of that colour more under the mouse
        foreach (var (name, tone) in new[] { ("tinted accent", accent), ("tinted ok", Lch(0.62, 0.16, 150)), ("tinted bad", Lch(0.6, 0.2, 27)) })
        {
            var own = Mix(tone, 0.18, surface);
            var ink = Mix(tone, 0.55, text);
            var shown = dark ? ink : Lch(Math.Min(ink.L, 0.46), ink.C, ink.H);     // --over-ink
            Add(name, own, Mix(ink, 0.12, own), shown);
        }

        Lab Of(double[] light, double[] night) => dark ? Lch(night[0], night[1], night[2]) : Lch(light[0], light[1], light[2]);
        void Chip(string name, Lab ink, Lab own) => Add(name, own, Mix(ink, 0.12, own), ink);
        Chip("chip danger", Of([0.5, 0.2, 27], [0.8, 0.13, 27]), Mix(danger, 0.13, surface));
        Chip("chip warn", Of([0.42, 0.13, 65], [0.92, 0.12, 85]), Mix(Of([0.74, 0.18, 68], [0.85, 0.18, 82]), 0.18, surface));
        Chip("chip info", Of([0.42, 0.17, 255], [0.88, 0.1, 250]), Mix(Of([0.55, 0.21, 255], [0.78, 0.16, 250]), 0.14, surface));
        double[][][] cats =
        [
            [[0.66, 0.17, 255], [0.76, 0.15, 255]], [[0.81, 0.16, 78], [0.87, 0.15, 85]], [[0.72, 0.18, 150], [0.80, 0.17, 150]], [[0.70, 0.19, 350], [0.79, 0.16, 350]], [[0.76, 0.13, 200], [0.84, 0.12, 200]],
            [[0.75, 0.18, 52], [0.81, 0.16, 55]], [[0.64, 0.19, 300], [0.75, 0.16, 300]], [[0.84, 0.19, 128], [0.89, 0.18, 128]], [[0.68, 0.19, 25], [0.76, 0.17, 25]], [[0.70, 0.11, 62], [0.78, 0.10, 65]],
        ];
        foreach (var (pair, i) in cats.Select((p, i) => (p, i)))
        {
            var cat = Of(pair[0], pair[1]);
            Chip($"chip of category {i}", Mix(cat, 0.48, text), Mix(cat, 0.18, surface));
            Chip($"chosen category chip {i}", Mix(cat, 0.4, text), Mix(cat, 0.16, surface));
            Chip($"ticked chip {i}", Mix(cat, 0.4, text), Mix(cat, 0.22, surface));
            Chip($"ticked tile {i}", text, Mix(cat, 0.2, surface));
        }

        // see-through grounds, composited over the card as the browser does
        var card = Srgb(surface);
        void SeeThrough(string name, Lab ink, Lab soft, double alpha)
        {
            var share = 0.12 + alpha * 0.88;
            keys.Add(new(name, Over(Srgb(soft), alpha, card), Over(Srgb(Mix(ink, 0.12 / share, soft)), share, card), Srgb(ink)));
        }
        SeeThrough("chip ok", Of([0.4, 0.14, 152], [0.9, 0.15, 152]), Of([0.68, 0.2, 152], [0.82, 0.23, 152]), 0.15);
        SeeThrough("ticked label chip", accentInk, Lch(dark ? 0.8 : 0.55, Math.Min(c, dark ? 0.12 : 0.15), hue), neutral ? (dark ? 0.1 : 0.06) : (dark ? 0.14 : 0.11));
        keys.Add(new("key without a fill", card, Over(Srgb(Lch(dark ? 0.8 : 0.55, Math.Min(c, dark ? 0.12 : 0.15), hue)), dark ? 0.14 : 0.11, card), Srgb(accentInk)));
        var setIn = dark ? [.. card.Select(v => v * 0.7)] : Srgb(Lch(0.955, Math.Min(c, 0.01), hue));      // dark: black at 0.3 over the card
        keys.Add(new("chosen chip", setIn, Over(Srgb(tint), 0.1, setIn), Srgb(accentInk)));
        return keys;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keys_answer_clearly_and_their_words_stay_readable_with_every_accent(bool dark)
    {
        var tokens = Repo.Read("src", "Base.Ui", "Kit", "tokens.css");
        foreach (var written in new[]
        {
            "--over-tint: light-dark(oklch(from var(--accent) 0.55 c h), oklch(from var(--accent) 0.7 c h));",
            "--over-soft: light-dark(oklch(from var(--accent-base) 0.55 min(c, 0.15) h / 0.11), oklch(from var(--accent-base) 0.8 min(c, 0.12) h / 0.14));",
            "--over-plate: color-mix(in oklab, var(--over-tint) var(--hover-share), var(--own));",
            "--over-row: color-mix(in oklab, var(--over-tint) var(--hover-share), var(--key-fill));",
            "--hover-share: 10%;",
            "--over-shade: light-dark(oklch(from var(--own) clamp(0, (0.45 - l) * 1000, 1) 0 0), oklch(from var(--own) clamp(0, (0.78 - l) * 1000, 1) 0 0));",
            "--over-filled: color-mix(in oklab, var(--over-shade) 9%, var(--own));",
            "--over-tinted: color-mix(in oklab, var(--btn-ink) 12%, var(--own));",
            "--over-ink: light-dark(oklch(from var(--btn-ink) min(l, 0.46) c h), var(--btn-ink));",
            "--over-danger-ink: color-mix(in oklab, var(--danger) 80%, var(--text));",
            "--over-danger-plate: color-mix(in oklab, var(--danger) 10%, var(--own));",
            "--btn-fill: light-dark(var(--surface), oklch(0.33 0 0));",
            "--key-fill: light-dark(var(--surface), oklch(0.36 0 0));",
            "--surface: light-dark(oklch(1 0 0), oklch(from var(--accent-base) 0.185 min(c, 0.016) h));",
            "--accent-from-hue: oklch(0.55 0.25 var(--accent-hue));",
            "--danger: light-dark(oklch(0.57 0.24 var(--danger-hue)), oklch(0.72 0.2 var(--danger-hue)));",
            "--on-danger: light-dark(oklch(0.99 0.01 var(--danger-hue)), oklch(0.2 0.05 var(--danger-hue)));",
            "--tile-ok: oklch(0.62 0.16 150);",
            "--tile-bad: oklch(0.6 0.2 27);",
        }) Assert.Contains(written, tokens);
        // the darker red word belongs to the white key only: on the solid red key (.btn.dgo.solid) it would be red on red
        Assert.Contains(".btn.dgo:where(:not(.solid, .go, .strong)):hover", Repo.Read("src", "Base.Ui", "Components", "Button", "Button.css"));

        var violet = Keys(Accents[0], dark).ToDictionary(k => k.Kind, k => Distance(k.Rest, k.Hover));
        var faults = new List<string>();
        foreach (var accent in Accents)
            foreach (var key in Keys(accent, dark))
            {
                var contrast = Contrast(key.Word, key.Hover);
                var share = Distance(key.Rest, key.Hover) / violet[key.Kind];
                if (contrast < 4.5) faults.Add($"{accent[0]}, {key.Kind}: words {contrast:0.00}:1");
                if (share < 0.7) faults.Add($"{accent[0]}, {key.Kind}: {share:P0} of the violet's answer");
            }
        Assert.True(faults.Count == 0, $"{(dark ? "dark" : "light")}: {string.Join("; ", faults)}");
    }

    /// <summary>The strong step (<see cref="Look.Hover"/>): the accent itself under the mouse, said on one line of tokens.css, with words that stay readable on it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_strong_hover_is_one_line_and_its_words_stay_readable_with_every_accent(bool dark)
    {
        Assert.Contains(":root[data-hover=\"strong\"] { --hover-share: 42%; --hover: color-mix(in oklab, var(--over-tint) 34%, transparent); }", Repo.Read("src", "Base.Ui", "Kit", "tokens.css"));
        var faults = new List<string>();
        foreach (var accent in Accents)
        {
            var from = accent[dark ? 2 : 1];
            var source = from.Length == 0 ? Lch(0.55, 0.25, 286) : Hex(from);
            double c = source.C, hue = source.H;
            var tint = Lch(dark ? 0.7 : 0.55, c, hue);
            var surface = dark ? Lch(0.185, Math.Min(c, 0.016), hue) : Lch(1, 0, 0);
            var side = dark ? Lch(0.27, 0, 0) : Lch(0.955, Math.Min(c, 0.026), hue);
            var text = Srgb(dark ? Lch(0.97, Math.Min(c, 0.008), hue) : Lch(0.18, Math.Min(c, 0.03), hue));
            foreach (var (name, ground) in new[]
            {
                ("white key", Srgb(Mix(tint, 0.42, dark ? Lch(0.33, 0, 0) : surface))), ("row", Srgb(Mix(tint, 0.42, dark ? Lch(0.36, 0, 0) : surface))),
                ("line on the page", Over(Srgb(tint), 0.34, Srgb(surface))), ("line in the side list", Over(Srgb(tint), 0.34, Srgb(side))),
            })
                if (Contrast(text, ground) is var found && found < 4.5) faults.Add($"{accent[0]}, {name}: {found:0.00}:1");
        }
        Assert.True(faults.Count == 0, $"{(dark ? "dark" : "light")}: {string.Join("; ", faults)}");
    }

    /// <summary>No part paints its own ground under the mouse: the quiet grounds of the kit stand behind <c>var(--hover, ...)</c>, so one token changes them all.</summary>
    [Fact]
    public void Every_quiet_ground_under_the_mouse_asks_the_one_token()
    {
        var bare = new System.Text.RegularExpressions.Regex(@"background(-color)?: (var\(--accent-soft\)|var\(--surface-2\)|color-mix\(in (oklab|srgb), var\(--(text|accent|accent-ink)\) \d+%, transparent\))");
        var faults = Directory.GetFiles(Path.Combine(Repo.Root, "src", "Base.Ui"), "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"([^{}]*)\{([^{}]*)\}").Where(m => m.Groups[1].Value.Contains(":hover") && bare.IsMatch(m.Groups[2].Value))
                .Select(m => $"{Path.GetFileName(f)}: {m.Groups[1].Value.Trim()}")).ToArray();
        Assert.True(faults.Length == 0, string.Join("; ", faults));
    }
}
