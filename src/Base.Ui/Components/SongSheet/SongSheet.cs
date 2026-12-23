namespace Base.Ui;

/// <summary>A piece of a line of a <see cref="SongSheet"/>: the text and the chord that stands above its start (null: none). A syllable is a piece without a space at its end ("Al", "le "), so the two stay one word.</summary>
public sealed record SongPart(string? Chord, string Text);

/// <summary>A verse or chorus: its <paramref name="Title"/> (null: none) and its <paramref name="Lines"/>, each a list of pieces.</summary>
public sealed record SongSection(string? Title, IReadOnlyList<IReadOnlyList<SongPart>> Lines);

/// <summary>
/// A song with the chords above their syllables (decision 931). Lines wrap between words; a word's syllables and their chords stay together (only a word wider than the line itself is cut between syllables).
/// The chords are drawn by the stylesheet from <c>data-chord</c>, so copying gives only the words; a line with chords holds its words once more for a screen reader and hides the drawn one from it.
/// </summary>
public sealed class SongSheet(IReadOnlyList<SongSection> sections) : IComponent
{
    private static readonly Attr DataChord = Attr.Data("chord");

    /// <summary>False: no chord is written at all.</summary>
    public bool ShowChords { get; init; } = true;

    /// <summary>The large size for a <see cref="StepStage"/>, centred.</summary>
    public bool Stage { get; init; }

    public void Write(ref Html h)
    {
        h.Use("c/SongSheet.css");
        h.Open(Tag.Div); h.Class("song-sheet"u8);
        if (Stage) h.Class("song-stage"u8);
        foreach (var section in sections)
        {
            h.Open(Tag.Section); h.Class("song-section"u8);
            if (section.Title is { } title) { h.Open(Tag.H3); h.Class("song-title"u8); h.Text(title); h.Close(Tag.H3); }
            foreach (var line in section.Lines) WriteLine(ref h, line);
            h.Close(Tag.Section);
        }
        h.Close(Tag.Div);
    }

    private void WriteLine(ref Html h, IReadOnlyList<SongPart> line)
    {
        var chords = false;
        if (ShowChords)
            foreach (var part in line) if (!string.IsNullOrWhiteSpace(part.Chord)) { chords = true; break; }
        h.Open(Tag.P); h.Class("song-line"u8);
        if (!chords)
        {
            foreach (var part in line) h.Text(part.Text);
            h.Close(Tag.P);
            return;
        }
        h.Open(Tag.Span); h.Class("sr-only"u8); h.Class("song-said"u8);
        foreach (var part in line) h.Text(part.Text);
        h.Close(Tag.Span);
        h.Open(Tag.Span); h.Set(Attr.AriaHidden, "true");
        WriteWords(ref h, line);
        h.Close(Tag.Span);
        h.Close(Tag.P);
    }

    /// <summary>
    /// The line as words: a piece is cut after each space (its chord stays with its first cut), and the cuts up to a space are one word. A word without a chord is plain text; one with a chord is a span that does not
    /// break, holding one span per cut. The space between two words stands outside, so the line breaks there.
    /// </summary>
    private static void WriteWords(ref Html h, IReadOnlyList<SongPart> line)
    {
        var word = new List<(string? Chord, int Part, int From, int Length)>();
        for (var p = 0; p < line.Count; p++)
        {
            var text = line[p].Text;
            var chord = string.IsNullOrWhiteSpace(line[p].Chord) ? null : line[p].Chord;
            var from = 0;
            do
            {
                var to = from;
                while (to < text.Length && !char.IsWhiteSpace(text[to])) to++;
                var length = to - from;
                if (length > 0 || chord is not null) word.Add((chord, p, from, length));
                chord = null;
                if (to == text.Length) break;
                WriteWord(ref h, line, word);
                h.Text(" ");
                from = to + 1;
            }
            while (from < text.Length);
        }
        WriteWord(ref h, line, word);
    }

    private static void WriteWord(ref Html h, IReadOnlyList<SongPart> line, List<(string? Chord, int Part, int From, int Length)> word)
    {
        if (word.Count == 0) return;
        var chorded = false;
        foreach (var cut in word) chorded |= cut.Chord is not null;
        if (!chorded)
        {
            foreach (var cut in word) h.Text(line[cut.Part].Text.AsSpan(cut.From, cut.Length));
        }
        else
        {
            h.Open(Tag.Span); h.Class("song-word"u8);
            foreach (var cut in word)
            {
                h.Open(Tag.Span); h.Class("song-syl"u8);
                if (cut.Length == 0) h.Class("song-gap"u8);
                if (cut.Chord is { } chord) h.Set(DataChord, chord);
                h.Text(line[cut.Part].Text.AsSpan(cut.From, cut.Length));
                h.Close(Tag.Span);
            }
            h.Close(Tag.Span);
        }
        word.Clear();
    }
}
