namespace Base.Ui;

/// <summary>
/// A piece for <see cref="ScoreView"/>: <paramref name="Beats"/> per measure of the note value <paramref name="BeatUnit"/> (4 in 3/4), the key signature in fifths (2 = D major, -1 = F major) and the measures. A small model of what a learning app
/// writes, not a file format: one voice per hand, whole to eighth notes with dots, rests, accidentals and ties within a system.
/// </summary>
public sealed record ScoreSheet(int Beats, int BeatUnit, int Fifths, IReadOnlyList<ScoreMeasure> Measures);

/// <summary>One measure: the notes of the right and of the left hand, one after the other.</summary>
public sealed record ScoreMeasure(IReadOnlyList<ScoreNote> Right, IReadOnlyList<ScoreNote> Left);

/// <summary>
/// A note or a rest. <paramref name="Id"/> names it for a script (<c>data-id</c>), <paramref name="Pitch"/> is a letter, an optional <c>#</c> or <c>b</c> and the octave (<c>F#4</c>, middle C is <c>C4</c>; German words such as H are what a person reads,
/// never what is written here), null for a rest; <paramref name="Beats"/> is its length in the beats of the sheet, <paramref name="Finger"/> 1 to 5 or null.
/// </summary>
public sealed record ScoreNote(string Id, string? Pitch, double Beats, int? Finger = null)
{
    /// <summary>Tied to the next note of the same hand with the same pitch (a curve between the two, when both stand in one system).</summary>
    public bool Tie { get; init; }

    public bool IsRest => Pitch is null;

    public static ScoreNote Rest(string id, double beats) => new(id, null, beats);
}
