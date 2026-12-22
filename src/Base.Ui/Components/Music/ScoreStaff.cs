namespace Base.Ui;

internal enum ScoreClef { Treble, Bass }

internal enum ScoreAccidental { None, Sharp, Flat, Natural }

/// <summary>The rules of a staff that <see cref="ScoreView"/> follows. A position counts half staff spaces up from the bottom line: 0 is the bottom line, 8 the top line, 4 the middle line.</summary>
internal static class ScoreStaff
{
    private static readonly int[] SharpOrder = [3, 0, 4, 1, 5, 2, 6], FlatOrder = [6, 2, 5, 1, 4, 0, 3];
    private static readonly int[] SharpPositions = [8, 5, 9, 6, 3, 7, 4], FlatPositions = [4, 7, 3, 6, 2, 5, 1];

    public static int Position(ScorePitch pitch, ScoreClef clef) => pitch.Diatonic - (clef == ScoreClef.Treble ? 30 : 18);     // E4 and G2 stand on the bottom line

    /// <summary>The positions of the ledger lines a note at this position needs, from the staff outwards.</summary>
    public static IReadOnlyList<int> Ledgers(int position)
    {
        var lines = new List<int>();
        for (var p = -2; p >= position; p -= 2) lines.Add(p);
        for (var p = 10; p <= position; p += 2) lines.Add(p);
        return lines;
    }

    /// <summary>A note below the middle line has its stem up; on the line and above, down.</summary>
    public static bool StemUp(int position) => position < 4;

    /// <summary>What the key signature does to a letter: 1, -1 or 0.</summary>
    public static int KeyAlter(int step, int fifths) =>
        fifths > 0 ? (Array.IndexOf(SharpOrder, step) < fifths ? 1 : 0) : fifths < 0 ? (Array.IndexOf(FlatOrder, step) < -fifths ? -1 : 0) : 0;

    /// <summary>The positions of the signs of a key signature, left to right.</summary>
    public static IReadOnlyList<int> SignaturePositions(int fifths, ScoreClef clef)
    {
        if (fifths is < -7 or > 7) throw new ArgumentOutOfRangeException(nameof(fifths), "A key signature has -7 to 7 fifths.");
        var from = fifths >= 0 ? SharpPositions : FlatPositions;
        var down = clef == ScoreClef.Bass ? 2 : 0;
        return [.. from.Take(Math.Abs(fifths)).Select(p => p - down)];
    }
}

/// <summary>
/// The accidentals of one staff within one measure: a sign stands only where the note differs from what already holds for its letter and octave (the key signature, or an earlier sign of this measure), and then holds to the bar line.
/// </summary>
internal sealed class MeasureAccidentals(int fifths)
{
    private readonly Dictionary<int, int> _held = [];

    public ScoreAccidental Take(ScorePitch pitch)
    {
        var holds = _held.TryGetValue(pitch.Diatonic, out var a) ? a : ScoreStaff.KeyAlter(pitch.Step, fifths);
        if (pitch.Alter == holds) return ScoreAccidental.None;
        _held[pitch.Diatonic] = pitch.Alter;
        return pitch.Alter switch { 1 => ScoreAccidental.Sharp, -1 => ScoreAccidental.Flat, _ => ScoreAccidental.Natural };
    }
}
