using System.Globalization;

namespace Base.Ui;

/// <summary>The one colour arithmetic of the base (oklch and sRGB, <c>#rrggbb</c>): the icons of the installable frame and the layered app icon (<see cref="AppIconArt"/>) are made with it. Moved here from the web layer so both draw with the same numbers (C-14).</summary>
public static class Oklch
{
    public static string Hex((double R, double G, double B) c) => $"#{Byte(c.R):x2}{Byte(c.G):x2}{Byte(c.B):x2}";
    private static int Byte(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);

    public static (double R, double G, double B) Parse(string hex) =>
        (int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber) / 255.0, int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber) / 255.0, int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber) / 255.0);

    public static double Lin(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    private static double Gamma(double c) => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

    public static (double L, double C, double H) To((double R, double G, double B) c)
    {
        double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        double L = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        double A = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
        double B = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
        var h = Math.Atan2(B, A) * 180 / Math.PI;
        return (L, Math.Sqrt(A * A + B * B), h < 0 ? h + 360 : h);
    }

    /// <summary>oklch to sRGB; a colour outside the screen gamut loses chroma until it fits.</summary>
    public static (double R, double G, double B) From(double L, double C, double H)
    {
        for (var i = 0; i < 40; i++)
        {
            var a = C * Math.Cos(H * Math.PI / 180);
            var b = C * Math.Sin(H * Math.PI / 180);
            var l = Math.Pow(L + 0.3963377774 * a + 0.2158037573 * b, 3);
            var m = Math.Pow(L - 0.1055613458 * a - 0.0638541728 * b, 3);
            var s = Math.Pow(L - 0.0894841775 * a - 1.2914855480 * b, 3);
            double r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
            double g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
            double bl = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
            const double eps = 0.0005;
            if (r is >= -eps and <= 1 + eps && g is >= -eps and <= 1 + eps && bl is >= -eps and <= 1 + eps || C < 1e-4)
                return (Gamma(Math.Clamp(r, 0, 1)), Gamma(Math.Clamp(g, 0, 1)), Gamma(Math.Clamp(bl, 0, 1)));
            C *= 0.92;
        }
        return (Gamma(L), Gamma(L), Gamma(L));
    }
}
