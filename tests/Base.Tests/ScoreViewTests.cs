using Base.Ui;

namespace Base.Tests;

/// <summary>The score (ScoreView, decision 914): where a pitch stands, its ledger lines and stem, which accidental is written, the room of the notes and the encoded words.</summary>
public class ScoreViewTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("score.label", "Notes, bars {from} to {to}"), ("score.note.c", "C"), ("score.note.d", "D"), ("score.note.e", "E"), ("score.note.f", "F"), ("score.note.g", "G"), ("score.note.a", "A"),
        ("score.note.b", "H"), ("score.note.bflat", "B")));

    [Theory]
    [InlineData("E4", false, 0, "")]
    [InlineData("F5", false, 8, "")]
    [InlineData("C4", false, -2, "-2")]
    [InlineData("B3", false, -3, "-2")]
    [InlineData("A3", false, -4, "-2,-4")]
    [InlineData("A5", false, 10, "10")]
    [InlineData("C6", false, 12, "10,12")]
    [InlineData("G2", true, 0, "")]
    [InlineData("C4", true, 10, "10")]
    [InlineData("C2", true, -4, "-2,-4")]
    public void A_pitch_stands_at_its_place_with_its_ledger_lines(string pitch, bool bass, int position, string ledgers)
    {
        Assert.Equal(position, ScoreStaff.Position(ScorePitch.Parse(pitch), bass ? ScoreClef.Bass : ScoreClef.Treble));
        Assert.Equal(ledgers, string.Join(',', ScoreStaff.Ledgers(position)));
    }

    [Fact]
    public void Stems_go_up_below_the_middle_line()
    {
        Assert.True(ScoreStaff.StemUp(ScoreStaff.Position(ScorePitch.Parse("A4"), ScoreClef.Treble)));
        Assert.False(ScoreStaff.StemUp(ScoreStaff.Position(ScorePitch.Parse("B4"), ScoreClef.Treble)));
        Assert.False(ScoreStaff.StemUp(ScoreStaff.Position(ScorePitch.Parse("E5"), ScoreClef.Treble)));
    }

    [Theory]
    [InlineData("F#4", 1, "")]                       // the key has the sharp
    [InlineData("F4", 1, "Natural")]
    [InlineData("F4 F4 F#4", 1, "Natural,,Sharp")]   // a sign holds to the bar line
    [InlineData("F#4 F#5", 0, "Sharp,Sharp")]        // only in its own octave
    [InlineData("Bb3 B3 Bb3", -1, ",Natural,Flat")]
    [InlineData("C#4 C#4", 0, "Sharp,")]
    public void A_sign_is_written_only_where_the_note_differs_from_what_holds(string notes, int fifths, string signs)
    {
        var held = new MeasureAccidentals(fifths);
        Assert.Equal(signs, string.Join(',', notes.Split(' ').Select(n => held.Take(ScorePitch.Parse(n)) is var a and not ScoreAccidental.None ? a.ToString() : "")));
    }

    [Fact]
    public void A_pitch_word_and_a_midi_number_say_the_same()
    {
        Assert.Equal(60, ScorePitch.Parse("C4").Midi);
        Assert.Equal(66, ScorePitch.Parse("F#4").Midi);
        Assert.Equal(58, ScorePitch.Parse("Bb3").Midi);
        Assert.Equal(ScorePitch.Parse("F#4"), ScorePitch.OfMidi(66));
        foreach (var bad in new[] { "H4", "C", "C44", "Cx4", "c4" }) Assert.Throws<ArgumentException>(() => ScorePitch.Parse(bad));
    }

    [Theory]
    [InlineData(150, false)]
    [InlineData(60, false)]
    [InlineData(150, true)]
    public void Eighths_never_overlap(double share, bool signs)
    {
        var onsets = Enumerable.Range(0, 8).Select(i => i * 0.5).ToArray();
        var marks = onsets.Select(_ => signs).ToArray();
        var width = Math.Max(share, ScoreSpacing.MinWidth(onsets, marks, 4));
        var x = ScoreSpacing.Positions(onsets, marks, 4, width);
        for (var i = 1; i < x.Length; i++) Assert.True(x[i] - x[i - 1] >= ScoreSpacing.MinGap + (signs ? ScoreSpacing.AccidentalRoom : 0) - 0.001, $"{x[i - 1]} and {x[i]}");
        Assert.InRange(x[^1], 0, width - 6);
    }

    private static ScoreSheet Sheet(params ScoreMeasure[] measures) => new(4, 4, 1, measures);

    private static ScoreMeasure Measure(params ScoreNote[] right) => new(right, [ScoreNote.Rest("l", 4)]);

    [Fact]
    public void A_note_carries_its_data_and_words_are_encoded()
    {
        var sheet = Sheet(Measure(new ScoreNote("<a>", "B4", 1, 3), new ScoreNote("b", "F#4", 0.5), new ScoreNote("c", "Bb4", 0.5), ScoreNote.Rest("d", 2)), Measure(new ScoreNote("e", "C4", 4)));
        var html = Render(new ScoreView(sheet) { Names = true });
        Assert.Contains("data-id=\"&lt;a&gt;\" data-n=\"71\" data-b=\"0\" data-l=\"1\" data-h=\"r\" data-m=\"1\"", html);
        Assert.DoesNotContain("<a>", html);
        Assert.Contains("data-b=\"4\"", html);
        Assert.Contains(">H</text>", html); Assert.Contains(">B</text>", html); Assert.Contains(">F♯</text>", html);
        Assert.Contains("aria-label=\"Notes, bars 1 to 2\"", html);
        Assert.Contains("class=\"sc-cursor\" data-b=\"3\"", html);
        // nothing that needs a further request or could be shared between two scores
        Assert.DoesNotContain(" id=\"", html); Assert.DoesNotContain("style=", html); Assert.DoesNotContain("<use", html); Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void Lines_hold_two_measures_and_measures_outside_the_range_are_faded()
    {
        var one = Measure(new ScoreNote("a", "C4", 4));
        var sheet = Sheet(one, one, one);
        Assert.Equal(2, Render(new ScoreView(sheet)).Split("<li class=\"score-line\"").Length - 1);
        var band = Render(new ScoreView(sheet) { Layout = ScoreLayout.Band, Hands = ScoreHands.Both, FirstMeasure = 2, LastMeasure = 2 });
        Assert.Single(band.Split("<svg").Skip(1));
        Assert.Contains("score two score-band", band);
        Assert.Contains("class=\"sc-n off\"", band);
        Assert.Contains("class=\"sc-n sc-l off\"", band);
        Assert.Contains("sc-brace", band);
    }

    [Fact]
    public void A_measure_that_is_too_full_or_a_value_that_is_no_note_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Render(new ScoreView(Sheet(Measure(new ScoreNote("a", "C4", 3), new ScoreNote("b", "C4", 2))))));
        Assert.Throws<InvalidOperationException>(() => Render(new ScoreView(Sheet(Measure(new ScoreNote("a", "C4", 0.3))))));
    }
}
