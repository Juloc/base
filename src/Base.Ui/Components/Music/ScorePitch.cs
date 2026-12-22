namespace Base.Ui;

/// <summary>A pitch read from a word such as <c>F#4</c> or <c>Bb3</c>: the letter (0 = C to 6 = B), the alteration (-1, 0, 1) and the octave. Middle C is <c>C4</c> (midi 60).</summary>
internal readonly record struct ScorePitch(int Step, int Alter, int Octave)
{
    private const string Letters = "CDEFGAB";
    private static readonly int[] Semitones = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>The place among all letters of all octaves: what the height on a staff counts.</summary>
    public int Diatonic => Step + 7 * Octave;

    public int Midi => Semitones[Step] + Alter + 12 * (Octave + 1);

    public static ScorePitch Parse(string pitch)
    {
        ArgumentNullException.ThrowIfNull(pitch);
        var alter = pitch.Length == 3 ? pitch[1] switch { '#' => 1, 'b' => -1, _ => 2 } : 0;
        var step = pitch.Length is 2 or 3 ? Letters.IndexOf(pitch[0]) : -1;
        if (step < 0 || alter > 1 || pitch[^1] is < '0' or > '8') throw new ArgumentException($"'{pitch}' is not a pitch: a letter C to B, an optional # or b, an octave 0 to 8.", nameof(pitch));
        return new(step, alter, pitch[^1] - '0');
    }

    /// <summary>The pitch of a midi number, a black key as the sharp.</summary>
    public static ScorePitch OfMidi(int midi)
    {
        var semitone = midi % 12;
        var at = Array.FindLastIndex(Semitones, s => s <= semitone);
        return new(at, semitone - Semitones[at], midi / 12 - 1);
    }

    /// <summary>
    /// The name of the letter in the person's language (German says H for B, and B for B flat), with the sign of a sharp or a flat.
    /// </summary>
    internal string Name(ref Html h)
    {
        if (Step == 6 && Alter == -1) return h.Plain("score.note.bflat");
        var letter = h.Plain(Step switch { 0 => "score.note.c", 1 => "score.note.d", 2 => "score.note.e", 3 => "score.note.f", 4 => "score.note.g", 5 => "score.note.a", _ => "score.note.b" });
        return Alter switch { 1 => letter + "♯", -1 => letter + "♭", _ => letter };
    }
}
