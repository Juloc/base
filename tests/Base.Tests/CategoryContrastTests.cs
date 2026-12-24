using System.Globalization;
using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>Text on a calendar's category colours reads (decision 1026): the dark text on each of the ten fills and the page's text on each pale mix the calendar parts draw, at least 4.5:1, light and dark (WCAG 1.4.3).</summary>
public class CategoryContrastTests
{
    private readonly record struct Lab(double L, double A, double B)
    {
        public static Lab Of(double l, double c, double h) => new(l, c * Math.Cos(h * Math.PI / 180), c * Math.Sin(h * Math.PI / 180));
        public Lab Mix(Lab other, double share) => new(L * share + other.L * (1 - share), A * share + other.A * (1 - share), B * share + other.B * (1 - share));
        public double Luminance
        {
            get
            {
                var l = Math.Pow(L + 0.3963377774 * A + 0.2158037573 * B, 3);
                var m = Math.Pow(L - 0.1055613458 * A - 0.0638541728 * B, 3);
                var s = Math.Pow(L - 0.0894841775 * A - 1.2914855480 * B, 3);
                static double In(double v) => Math.Clamp(v, 0, 1);
                return 0.2126 * In(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s)
                    + 0.7152 * In(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s)
                    + 0.0722 * In(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
            }
        }
    }

    private static double Ratio(Lab a, Lab b)
    {
        double x = a.Luminance, y = b.Luminance;
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [Fact]
    public void Text_on_every_category_colour_and_on_every_pale_mix_of_it_reads_in_light_and_dark()
    {
        var tokens = Repo.Read("src", "Base.Ui", "Kit", "tokens.css");
        var cats = Regex.Matches(tokens, @"--cat-(\d): light-dark\(oklch\(([\d.]+) ([\d.]+) ([\d.]+)\), oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)\)");
        Assert.Equal(10, cats.Count);
        var on = Regex.Match(tokens, @"--on-cat: oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)");
        var ink = Lab.Of(N(on.Groups[1].Value), N(on.Groups[2].Value), N(on.Groups[3].Value));
        // the lightness of the page's surface and text, light and dark; their faint colour (the accent's hue) does not move the ratio
        var surface = Regex.Match(tokens, @"--surface: light-dark\(oklch\(([\d.]+) 0 0\), oklch\(from var\(--accent-base\) ([\d.]+) ");
        var text = Regex.Match(tokens, @"--text: light-dark\(oklch\(from var\(--accent-base\) ([\d.]+) min\(c, [\d.]+\) h\), oklch\(from var\(--accent-base\) ([\d.]+) ");
        Assert.True(on.Success && surface.Success && text.Success, "the tokens changed their form: read them here");
        var mixes = new[] { "TimeGrid", "Agenda", "MonthGrid" }
            .SelectMany(part => Regex.Matches(Repo.Read("src", "Base.Ui", "Components", part, part + ".css"), @"var\(--cat\) (\d+)%, var\(--surface\)\)").Select(m => N(m.Groups[1].Value) / 100))
            .Distinct().ToArray();
        Assert.NotEmpty(mixes);
        var bad = new List<string>();
        foreach (Match c in cats)
            for (var scheme = 0; scheme < 2; scheme++)
            {
                var fill = Lab.Of(N(c.Groups[2 + scheme * 3].Value), N(c.Groups[3 + scheme * 3].Value), N(c.Groups[4 + scheme * 3].Value));
                var name = $"cat-{c.Groups[1].Value} {(scheme == 0 ? "light" : "dark")}";
                if (Ratio(ink, fill) < 4.5) bad.Add($"{name}: {Ratio(ink, fill):0.00}");
                var page = Lab.Of(N(surface.Groups[1 + scheme].Value), 0, 0);
                var words = Lab.Of(N(text.Groups[1 + scheme].Value), 0, 0);
                foreach (var share in mixes)
                    if (Ratio(words, fill.Mix(page, share)) < 4.5) bad.Add($"{name} mixed {share:0.00}: {Ratio(words, fill.Mix(page, share)):0.00}");
            }
        Assert.True(bad.Count == 0, "text does not read:\n" + string.Join("\n", bad));
    }
}
