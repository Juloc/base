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
            "--over-plate: color-mix(in oklab, var(--accent) 6%, var(--own));",
            "--over-row: color-mix(in oklab, var(--accent) 6%, var(--key-fill));",
            "--over-filled: color-mix(in oklab, var(--over-shade) 9%, var(--own));",
            "--over-danger-ink: color-mix(in oklab, var(--danger) 80%, var(--text));",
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
            ("white key, text", Contrast(Srgb(text), Srgb(Mix(accent, 0.06, btn)))),
            ("white key, red text", Contrast(Srgb(Mix(danger, 0.8, text)), Srgb(Mix(accent, 0.06, btn)))),
            ("accent key", Contrast(Srgb(onAccent), Srgb(Mix(shade, 0.09, accent)))),
            ("red key", Contrast(Srgb(onDanger), Srgb(Mix(shade, 0.09, danger)))),
            ("row", Contrast(Srgb(text), Srgb(Mix(accent, 0.06, key)))),
        };
        foreach (var (name, tone) in new[] { ("tinted accent", accent), ("tinted ok", Lch(0.62, 0.16, 150)), ("tinted bad", Lch(0.6, 0.2, 27)) })
        {
            var own = Mix(tone, 0.18, surface);
            found.Add((name, Contrast(Srgb(Mix(tone, 0.55, text)), Srgb(Mix(shade, 0.09, own)))));
        }

        Assert.All(found, f => Assert.True(f.Ratio >= 4.5, $"{(dark ? "dark" : "light")}, {f.What}: {f.Ratio:0.00}"));
    }
}
