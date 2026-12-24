namespace Base.Tests;

/// <summary>
/// Under the mouse (decision 1037) the words of a key stay readable: at least 4.5:1 on every hovered ground, light and dark, for the look's default accent.
/// Only the new grounds are looked at (the contrast checks of the tokens at rest were removed on the owner's word, decision 70).
/// The colours are those of tokens.css, each asserted to still be written there; the mixes are worked out as a browser does (in oklab, composited in sRGB).
/// </summary>
public class HoverContrastTests
{
    private readonly record struct Lab(double L, double A, double B);

    private static Lab Lch(double l, double c, double h) => new(l, c * Math.Cos(h * Math.PI / 180), c * Math.Sin(h * Math.PI / 180));
    private static Lab Mix(Lab a, double share, Lab b) => new(a.L * share + b.L * (1 - share), a.A * share + b.A * (1 - share), a.B * share + b.B * (1 - share));

    private static double[] Srgb(Lab c)
    {
        double l = Math.Pow(c.L + 0.3963377774 * c.A + 0.2158037573 * c.B, 3), m = Math.Pow(c.L - 0.1055613458 * c.A - 0.0638541728 * c.B, 3), s = Math.Pow(c.L - 0.0894841775 * c.A - 1.2914855480 * c.B, 3);
        double[] linear = [4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s, -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s];
        return [.. linear.Select(v => Math.Clamp(v, 0, 1)).Select(v => v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055)];
    }

    private static double Luminance(double[] c)
    {
        static double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Lin(c[0]) + 0.7152 * Lin(c[1]) + 0.0722 * Lin(c[2]);
    }

    private static double Contrast(double[] a, double[] b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Words_stay_readable_under_the_mouse(bool dark)
    {
        var tokens = Repo.Read("src", "Base.Ui", "Kit", "tokens.css");
        foreach (var written in new[]
        {
            "--over-plate: color-mix(in oklab, var(--accent) 10%, var(--own));",
            "--over-row: color-mix(in oklab, var(--accent) 10%, var(--key-fill));",
            "--over-tinted: color-mix(in oklab, var(--btn-ink) 12%, var(--own));",
            "--over-filled: color-mix(in oklab, var(--over-shade) 9%, var(--own));",
            "--over-danger-ink: color-mix(in oklab, var(--danger) 80%, var(--text));",
            "--over-danger-plate: color-mix(in oklab, var(--danger) 10%, var(--own));",
            "--over-shade: light-dark(oklch(0 0 0), oklch(1 0 0));",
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

        const double hue = 286;
        var surface = dark ? Lch(0.185, 0.016, hue) : Lch(1, 0, 0);
        var btn = dark ? Lch(0.33, 0, 0) : surface;
        var key = dark ? Lch(0.36, 0, 0) : surface;
        var shade = dark ? Lch(1, 0, 0) : Lch(0, 0, 0);
        var text = dark ? Lch(0.97, 0.008, hue) : Lch(0.18, 0.03, hue);
        var accent = Lch(dark ? 0.7 : 0.55, 0.25, hue);
        var onAccent = Luminance(Srgb(accent)) < 0.1795 ? Lch(1, 0, 0) : Lch(0, 0, 0);
        var danger = dark ? Lch(0.72, 0.2, 27) : Lch(0.57, 0.24, 27);
        var onDanger = dark ? Lch(0.2, 0.05, 27) : Lch(0.99, 0.01, 27);

        var found = new List<(string What, double Ratio)>
        {
            ("white key, text", Contrast(Srgb(text), Srgb(Mix(accent, 0.1, btn)))),
            ("white key, red text", Contrast(Srgb(Mix(danger, 0.8, text)), Srgb(Mix(danger, 0.1, btn)))),
            ("accent key", Contrast(Srgb(onAccent), Srgb(Mix(shade, 0.09, accent)))),
            ("red key", Contrast(Srgb(onDanger), Srgb(Mix(shade, 0.09, danger)))),
            ("row", Contrast(Srgb(text), Srgb(Mix(accent, 0.1, key)))),
        };
        foreach (var (name, tone) in new[] { ("tinted accent", accent), ("tinted ok", Lch(0.62, 0.16, 150)), ("tinted bad", Lch(0.6, 0.2, 27)) })
        {
            var ink = Mix(tone, 0.55, text);
            found.Add((name, Contrast(Srgb(ink), Srgb(Mix(ink, 0.12, Mix(tone, 0.18, surface))))));
        }

        // the coloured chips and the ticked ones: a soft ground of a tone, its own word colour, and 12 % of that colour more under the mouse
        void Tinted(string name, Lab ink, Lab own) => found.Add((name, Contrast(Srgb(ink), Srgb(Mix(ink, 0.12, own)))));
        Lab Of(double[] light, double[] night) => dark ? Lch(night[0], night[1], night[2]) : Lch(light[0], light[1], light[2]);
        Tinted("chip danger", Of([0.5, 0.2, 27], [0.8, 0.13, 27]), Mix(danger, 0.13, surface));
        Tinted("chip warn", Of([0.42, 0.13, 65], [0.92, 0.12, 85]), Mix(Of([0.74, 0.18, 68], [0.85, 0.18, 82]), 0.18, surface));
        Tinted("chip info", Of([0.42, 0.17, 255], [0.88, 0.1, 250]), Mix(Of([0.55, 0.21, 255], [0.78, 0.16, 250]), 0.14, surface));
        double[][][] cats =
        [
            [[0.66, 0.17, 255], [0.76, 0.15, 255]], [[0.81, 0.16, 78], [0.87, 0.15, 85]], [[0.72, 0.18, 150], [0.80, 0.17, 150]], [[0.70, 0.19, 350], [0.79, 0.16, 350]], [[0.76, 0.13, 200], [0.84, 0.12, 200]],
            [[0.75, 0.18, 52], [0.81, 0.16, 55]], [[0.64, 0.19, 300], [0.75, 0.16, 300]], [[0.84, 0.19, 128], [0.89, 0.18, 128]], [[0.68, 0.19, 25], [0.76, 0.17, 25]], [[0.70, 0.11, 62], [0.78, 0.10, 65]],
        ];
        foreach (var (pair, i) in cats.Select((p, i) => (p, i)))
        {
            var cat = Of(pair[0], pair[1]);
            Tinted($"chip of category {i}", Mix(cat, 0.48, text), Mix(cat, 0.18, surface));
            Tinted($"chosen category chip {i}", Mix(cat, 0.4, text), Mix(cat, 0.16, surface));
            Tinted($"ticked chip {i}", Mix(cat, 0.4, text), Mix(cat, 0.22, surface));
            Tinted($"ticked tile {i}", text, Mix(cat, 0.2, surface));
        }
        // the ok chip and the ticked label sit on a see-through ground: composited as the browser does, over the card
        double[] Over(Lab colour, double alpha, double[] under) => [.. Srgb(colour).Zip(under, (top, below) => alpha * top + (1 - alpha) * below)];
        void SeeThrough(string name, Lab ink, Lab soft, double alpha)
        {
            var share = 0.12 + alpha * 0.88;
            var hovered = Mix(ink, 0.12 / share, soft);
            found.Add((name, Contrast(Srgb(ink), Over(hovered, share, Srgb(surface)))));
        }
        SeeThrough("chip ok", Of([0.4, 0.14, 152], [0.9, 0.15, 152]), Of([0.68, 0.2, 152], [0.82, 0.23, 152]), 0.15);
        SeeThrough("ticked label chip", Lch(dark ? 0.82 : 0.49, 0.14, hue), Of([0.55, 0.15, hue], [0.8, 0.12, hue]), dark ? 0.14 : 0.11);

        Assert.All(found, f => Assert.True(f.Ratio >= 4.5, $"{(dark ? "dark" : "light")}, {f.What}: {f.Ratio:0.00}"));
    }
}
