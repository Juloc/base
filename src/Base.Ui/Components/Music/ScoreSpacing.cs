namespace Base.Ui;

/// <summary>
/// Where the onsets of a measure stand, in the units of the svg: the longer a note, the more room after it (not in proportion: a half gets less than twice a quarter), an accidental gets room before it, and two heads never come closer than
/// <see cref="MinGap"/>; a measure with more notes than its share is made wider instead.
/// </summary>
internal static class ScoreSpacing
{
    /// <summary>The room between the centres of two heads (a head is under 15 units wide).</summary>
    public const double MinGap = 15;

    /// <summary>The room an accidental takes before its head.</summary>
    public const double AccidentalRoom = 15;

    private const double Before = 20, After = 6;

    private static readonly (double Quarters, double Weight)[] Curve = [(0, 0.6), (0.5, 0.95), (1, 1), (1.5, 1.4), (2, 1.65), (3, 2.6), (4, 4), (8, 8)];

    private static double Weight(double quarters)
    {
        for (var i = 1; i < Curve.Length; i++)
            if (quarters <= Curve[i].Quarters)
            {
                var (a, b) = (Curve[i - 1], Curve[i]);
                return a.Weight + (b.Weight - a.Weight) * (quarters - a.Quarters) / (b.Quarters - a.Quarters);
            }
        return quarters;
    }

    private static (double[] Weights, double Total, double Room) Parts(IReadOnlyList<double> onsets, IReadOnlyList<bool> signs, double length)
    {
        var w = new double[onsets.Count];
        double total = 0, room = 0;
        for (var i = 0; i < w.Length; i++)
        {
            w[i] = Weight((i + 1 < w.Length ? onsets[i + 1] : length) - onsets[i]);
            total += w[i];
            if (signs[i]) room += AccidentalRoom;
        }
        return (w, Math.Max(total, length), room);
    }

    /// <summary>The least width of the measure. Onsets and length in quarters, ascending; <paramref name="signs"/> says which onset carries an accidental.</summary>
    public static double MinWidth(IReadOnlyList<double> onsets, IReadOnlyList<bool> signs, double length)
    {
        if (onsets.Count == 0) return Before + After;
        var (w, total, room) = Parts(onsets, signs, length);
        return Before + After + room + total * MinGap / w.Min();
    }

    /// <summary>The place of each onset from the start of the measure, for a measure of this width (at least <see cref="MinWidth"/>).</summary>
    public static double[] Positions(IReadOnlyList<double> onsets, IReadOnlyList<bool> signs, double length, double width)
    {
        var x = new double[onsets.Count];
        if (x.Length == 0) return x;
        var (w, total, room) = Parts(onsets, signs, length);
        var unit = (width - Before - After - room) / total;
        var at = Before;
        for (var i = 0; i < x.Length; i++)
        {
            if (signs[i]) at += AccidentalRoom;
            x[i] = at;
            at += w[i] * unit;
        }
        return x;
    }
}
