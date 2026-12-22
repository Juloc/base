using System.Globalization;

namespace Base.Ui;

public enum ScoreHands { Right, Left, Both }

/// <summary>Lines: one svg for two measures, in a list. Band: one long svg that a script moves past a line.</summary>
public enum ScoreLayout { Lines, Band }

/// <summary>
/// A score written by the server as svg (decision 914): one staff with the clef of the hand, or a grand staff with a brace; key and time signature, ledger lines, accidentals, stems, flags, dots, rests, ties within a system, finger numbers and, if asked, note names.
/// The markup stands on its own (no font file, sprite, id or script is needed to draw it). In <see cref="ScoreLayout.Lines"/> two systems stand side by side in a wide box with both hands, or in a low window, else one below the other.
/// Every note is a <c>g</c> with <c>data-id</c>, <c>data-n</c> (midi number, none for a rest), <c>data-b</c> (beat in the piece), <c>data-l</c> (length), <c>data-h</c> (<c>r</c> or <c>l</c>) and <c>data-m</c> (measure number); every beat and every onset has a
/// <c>rect.sc-cursor</c> with <c>data-b</c>. A script sets the states as classes: <c>ok</c>, <c>late</c>, <c>miss</c> and <c>now</c> on a note, <c>on</c> on a cursor, <c>here</c> on a <c>li.score-line</c> (the others fade); in the band it moves <c>.score-run</c> by a transform.
/// </summary>
public sealed class ScoreView(ScoreSheet sheet) : IComponent
{
    private const double Space = 10, Top = 36, Gap = 46;

    private static readonly Attr Transform = Attr.Of("transform"), DataId = Attr.Data("id"), DataN = Attr.Data("n"), DataB = Attr.Data("b"), DataL = Attr.Data("l"), DataH = Attr.Data("h"), DataM = Attr.Data("m");

    public ScoreHands Hands { get; init; } = ScoreHands.Right;
    public ScoreLayout Layout { get; init; } = ScoreLayout.Lines;
    public bool Fingers { get; init; } = true;
    public bool Names { get; init; }

    /// <summary>The first and last measure in practice (from 1); the others are faded. Null: the last of the piece.</summary>
    public int FirstMeasure { get; init; } = 1;
    public int? LastMeasure { get; init; }

    /// <summary>The name of each svg for a screen reader, with <c>{from}</c> and <c>{to}</c> for its measures.</summary>
    public string LabelKey { get; init; } = "score.label";

    private sealed record Placed(ScoreNote Note, ScorePitch Pitch, double Beat, ScoreClef Clef, bool Left, ScoreAccidental Sign);

    public void Write(ref Html h)
    {
        if (sheet.Beats < 1 || sheet.BeatUnit is not (2 or 4 or 8)) throw new InvalidOperationException("A sheet has at least one beat of a half, a quarter or an eighth.");
        if (sheet.Measures.Count == 0) throw new InvalidOperationException("A sheet has at least one measure.");
        var measures = new List<Placed>[sheet.Measures.Count];
        for (var m = 0; m < measures.Length; m++) measures[m] = Place(m);
        var gap = StaffGap(measures);

        h.Open(Tag.Div); h.Class("score"u8); if (Hands == ScoreHands.Both) h.Class("two"u8); if (Layout == ScoreLayout.Band) h.Class("score-band"u8);
        if (Layout == ScoreLayout.Band)
        {
            h.Open(Tag.Div); h.Class("score-run"u8);
            Draw(ref h, measures, 0, measures.Length, 184, gap);
            h.Close(Tag.Div);
            h.Open(Tag.Span); h.Class("score-playline"u8); h.Set(Attr.AriaHidden, "true"); h.Close(Tag.Span);
        }
        else
        {
            h.Open(Tag.Ol); h.Class("score-lines"u8);
            var box = Hands == ScoreHands.Both ? 360.0 : 380.0;
            for (var from = 0; from < measures.Length; from += 2)
            {
                h.Open(Tag.Li); h.Class("score-line"u8);
                var x0 = Start(from == 0);
                Draw(ref h, measures, from, Math.Min(from + 2, measures.Length), (box - 8 - x0) / 2, gap);
                h.Close(Tag.Li);
            }
            h.Close(Tag.Ol);
        }
        h.Close(Tag.Div);
    }

    private double KeyWidth => sheet.Fifths == 0 ? 0 : Math.Abs(sheet.Fifths) * 11 + 4;

    private double Start(bool first) => (first ? 78 : 58) + KeyWidth;

    private List<Placed> Place(int m)
    {
        var measure = sheet.Measures[m];
        var placed = new List<Placed>();
        foreach (var left in (ReadOnlySpan<bool>)[false, true])
        {
            if (left ? Hands == ScoreHands.Right : Hands == ScoreHands.Left) continue;
            var clef = left ? ScoreClef.Bass : ScoreClef.Treble;
            var signs = new MeasureAccidentals(sheet.Fifths);
            var beat = m * sheet.Beats + 0.0;
            foreach (var n in left ? measure.Left : measure.Right)
            {
                _ = Value(n.Beats);
                var pitch = n.IsRest ? default : ScorePitch.Parse(n.Pitch!);
                placed.Add(new(n, pitch, beat, clef, left, n.IsRest ? ScoreAccidental.None : signs.Take(pitch)));
                beat += n.Beats;
            }
            if (beat > (m + 1) * sheet.Beats + 1e-6) throw new InvalidOperationException($"Measure {m + 1} holds more than {sheet.Beats} beats in one hand.");
        }
        return placed;
    }

    /// <summary>The note value in whole notes and whether it is dotted: whole to eighth.</summary>
    private (double Base, bool Dot) Value(double beats)
    {
        var v = beats / sheet.BeatUnit;
        foreach (var b in (ReadOnlySpan<double>)[1, 0.5, 0.25, 0.125])
        {
            if (Math.Abs(v - b) < 1e-6) return (b, false);
            if (Math.Abs(v - b * 1.5) < 1e-6) return (b, true);
        }
        throw new InvalidOperationException($"A note of {beats.ToString(CultureInfo.InvariantCulture)} beats in {sheet.Beats}/{sheet.BeatUnit} is no whole, half, quarter or eighth, plain or dotted.");
    }

    // the room between the two staves grows with the notes that reach into it
    private double StaffGap(List<Placed>[] measures)
    {
        if (Hands != ScoreHands.Both) return Gap;
        int low = 0, high = 8;
        foreach (var m in measures)
            foreach (var p in m.Where(p => !p.Note.IsRest))
            {
                var at = ScoreStaff.Position(p.Pitch, p.Clef);
                if (p.Left) high = Math.Max(high, at); else low = Math.Min(low, at);
            }
        return Math.Max(Gap, (-low + high - 8) * Space / 2 + 30);
    }

    private void Draw(ref Html h, List<Placed>[] measures, int from, int to, double share, double gap)
    {
        var two = Hands == ScoreHands.Both;
        var first = from == 0;
        var quarters = sheet.Beats * 4.0 / sheet.BeatUnit;
        var x0 = Start(first);
        double topB = Top + 4 * Space + gap, bot = (two ? topB : Top) + 4 * Space;

        // the onsets of each measure, its width and the place of each onset
        var starts = new double[to - from];
        var widths = new double[to - from];
        var places = new (double[] Beats, double[] X)[to - from];
        var at = x0;
        for (var m = from; m < to; m++)
        {
            var onsets = measures[m].Select(p => Math.Round(p.Beat - m * sheet.Beats, 4)).Append(0).Distinct().Order().ToArray();
            var signs = onsets.Select(b => measures[m].Any(p => p.Sign != ScoreAccidental.None && Math.Abs(p.Beat - m * sheet.Beats - b) < 1e-3)).ToArray();
            var inQuarters = onsets.Select(b => b * 4 / sheet.BeatUnit).ToArray();
            var width = Math.Max(share, ScoreSpacing.MinWidth(inQuarters, signs, quarters));
            places[m - from] = (onsets, ScoreSpacing.Positions(inQuarters, signs, quarters, width));
            starts[m - from] = at; widths[m - from] = width;
            at += width;
        }
        var w = at + 8;

        double minY = 0, maxY = bot + 26 + (Names && two ? 16 : 0);
        for (var m = from; m < to; m++)
            foreach (var p in measures[m].Where(p => !p.Note.IsRest))
            {
                var y = Y(p, two ? topB : Top);
                var up = ScoreStaff.StemUp(ScoreStaff.Position(p.Pitch, p.Clef));
                minY = Math.Min(minY, y - (up ? 58 : 34));
                maxY = Math.Max(maxY, y + (up ? 34 : 50));
            }

        h.Open(Tag.Svg); h.Class("score-svg"u8); h.Set(Attr.Viewbox, F($"0 {minY} {w} {maxY - minY}")); h.Set(Attr.Role, "img"); h.AttrT(Attr.AriaLabel, LabelKey, ("from", from + 1), ("to", to));

        for (var m = from; m < to; m++)
        {
            var (beats, xs) = places[m - from];
            var cursors = beats.Concat(Enumerable.Range(0, sheet.Beats).Select(b => (double)b)).Distinct().Order();
            foreach (var b in cursors)
            {
                h.Open(Tag.Rect); h.Class("sc-cursor"u8); h.Set(DataB, F($"{m * sheet.Beats + b}"));
                Box(ref h, starts[m - from] + Between(beats, xs, widths[m - from], b) - 14, Top - 28, 28, bot - Top + 48); h.Set(Attr.Rx, "14");
                h.Close(Tag.Rect);
            }
        }

        foreach (var t in two ? (ReadOnlySpan<double>)[Top, topB] : [Top])
            for (var i = 0; i < 5; i++) PathOf(ref h, "sc-st"u8, F($"M10 {t + i * Space}H{w - 8}"));
        PathOf(ref h, "sc-bar"u8, F($"M10 {Top}V{bot}"));
        if (two)
        {
            var mid = (Top + bot) / 2;
            PathOf(ref h, "sc-brace"u8, F($"M7 {Top}C-3 {Top + 30} 8 {mid - 22} 0 {mid}C8 {mid + 22} -3 {bot - 30} 7 {bot}C1 {bot - 30} 11 {mid + 22} 0 {mid}C11 {mid - 22} 1 {Top + 30} 7 {Top}Z"));
        }
        for (var i = 0; i < (two ? 2 : 1); i++)
        {
            var t = i == 0 ? Top : topB;
            var bass = Hands == ScoreHands.Left || i == 1;
            Glyph(ref h, "sc-clef"u8, bass ? ScoreGlyphs.Bass : ScoreGlyphs.Treble, 14, bass ? t + Space : t + 3 * Space);
            var signature = ScoreStaff.SignaturePositions(sheet.Fifths, bass ? ScoreClef.Bass : ScoreClef.Treble);
            for (var k = 0; k < signature.Count; k++)
                Sign(ref h, "sc-clef"u8, sheet.Fifths > 0 ? ScoreAccidental.Sharp : ScoreAccidental.Flat, 44 + k * 11, t + 4 * Space - signature[k] * Space / 2);
            if (first)
            {
                Words(ref h, "sc-time"u8, 61 + KeyWidth, t + 2 * Space - 0.5, sheet.Beats);
                Words(ref h, "sc-time"u8, 61 + KeyWidth, t + 4 * Space - 0.5, sheet.BeatUnit);
            }
        }
        Words(ref h, "sc-mnum"u8, 10, Top - 14, from + 1);

        for (var m = from; m < to; m++)
        {
            var end = starts[m - from] + widths[m - from];
            if (m == sheet.Measures.Count - 1)
            {
                PathOf(ref h, "sc-bar"u8, F($"M{end - 6} {Top}V{bot}"));
                h.Open(Tag.Path); h.Class("sc-bar"u8); h.Class("sc-thick"u8); h.Set(Attr.D, F($"M{end - 1.7} {Top}V{bot}")); h.Close(Tag.Path);
            }
            else PathOf(ref h, "sc-bar"u8, F($"M{end} {Top}V{bot}"));
        }

        var last = LastMeasure ?? sheet.Measures.Count;
        var ties = new List<(Placed Note, double X, double Y)>();
        for (var m = from; m < to; m++)
        {
            var (beats, xs) = places[m - from];
            var off = m + 1 < FirstMeasure || m + 1 > last;
            foreach (var p in measures[m])
            {
                var t = p.Left && two ? topB : Top;
                var rest = p.Note.IsRest;
                var x = starts[m - from] + Between(beats, xs, widths[m - from], p.Beat - m * sheet.Beats);
                var (value, dot) = Value(p.Note.Beats);
                if (rest && p.Note.Beats >= sheet.Beats - 1e-6) x = starts[m - from] + widths[m - from] / 2;

                h.Open(Tag.G); h.Class("sc-n"u8); if (p.Left) h.Class("sc-l"u8); if (off) h.Class("off"u8);
                h.Set(DataId, p.Note.Id); if (!rest) h.Set(DataN, F($"{p.Pitch.Midi}"));
                h.Set(DataB, F($"{p.Beat}")); h.Set(DataL, F($"{p.Note.Beats}")); h.Set(DataH, p.Left ? "l" : "r"); h.Set(DataM, F($"{m + 1}"));
                if (rest) Rest(ref h, value, dot, x, t);
                else
                {
                    var y = Y(p, t);
                    Note(ref h, p, value, dot, x, y, t, two);
                    ties.Add((p, x, y));
                }
                h.Close(Tag.G);
            }
        }
        foreach (var (p, x, y) in ties.Where(n => n.Note.Note.Tie))
        {
            var next = ties.FirstOrDefault(n => n.Note.Left == p.Left && n.Note.Pitch == p.Pitch && Math.Abs(n.Note.Beat - p.Beat - p.Note.Beats) < 1e-3);
            if (next.Note is null) continue;
            var side = ScoreStaff.StemUp(ScoreStaff.Position(p.Pitch, p.Clef)) ? 1 : -1;
            PathOf(ref h, "sc-tie"u8, F($"M{x + 6} {y + 6 * side}Q{(x + next.X) / 2} {y + 15 * side} {next.X - 6} {y + 6 * side}"));
        }
        h.Close(Tag.Svg);
    }

    private static double Y(Placed p, double staffTop) => staffTop + 4 * Space - ScoreStaff.Position(p.Pitch, p.Clef) * Space / 2;

    // a beat between two onsets stands between their places; after the last, towards the bar line
    private double Between(double[] beats, double[] xs, double width, double beat)
    {
        var i = 0;
        while (i + 1 < beats.Length && beats[i + 1] <= beat + 1e-3) i++;
        var (nextBeat, nextX) = i + 1 < beats.Length ? (beats[i + 1], xs[i + 1]) : (sheet.Beats, width - 6);
        return xs[i] + (nextX - xs[i]) * (beat - beats[i]) / (nextBeat - beats[i]);
    }

    private void Note(ref Html h, Placed p, double value, bool dot, double x, double y, double t, bool two)
    {
        var position = ScoreStaff.Position(p.Pitch, p.Clef);
        foreach (var line in ScoreStaff.Ledgers(position)) PathOf(ref h, "sc-ledger"u8, F($"M{x - 11} {t + 4 * Space - line * Space / 2}h22"));
        if (p.Sign != ScoreAccidental.None) Sign(ref h, "sc-acc"u8, p.Sign, x - (p.Sign == ScoreAccidental.Sharp ? 23 : 18), y);

        var whole = value >= 1;
        h.Open(Tag.Ellipse); h.Class("sc-head"u8); if (value >= 0.5) h.Class("hollow"u8);
        h.Set(Attr.Cx, F($"{x}")); h.Set(Attr.Cy, F($"{y}")); h.Set(Attr.Rx, whole ? "7.4" : "6.4"); h.Set(Attr.Ry, "4.8"); if (!whole) h.Set(Transform, F($"rotate(-20 {x} {y})"));
        h.Close(Tag.Ellipse);

        var up = ScoreStaff.StemUp(position);
        double stemX = up ? x + 5.9 : x - 5.9, middle = t + 2 * Space;
        var stemEnd = up ? Math.Min(y - 32, middle) : Math.Max(y + 32, middle);
        if (!whole) PathOf(ref h, "sc-stem"u8, F($"M{stemX} {y + (up ? -1.5 : 1.5)}V{stemEnd}"));
        if (dot) Dot(ref h, x + 12, y - (position % 2 == 0 ? 3.5 : 0));
        if (value <= 0.125) PathOf(ref h, "sc-flag"u8, up ? F($"M{stemX} {stemEnd}c1 10 11 10 7 22") : F($"M{stemX} {stemEnd}c1 -10 11 -10 7 -22"));

        var highest = whole || !up ? y - 7 : stemEnd;
        var lowest = whole || up ? y + 7 : stemEnd;
        var below = p.Left && two;
        var nameY = Math.Max(t + 4 * Space + 21, lowest + 12);
        if (Fingers && p.Note.Finger is { } finger)
        {
            var fy = below ? Math.Max(t + 4 * Space + 19, lowest + 14) : Math.Min(t - 13, highest - 5);
            Words(ref h, "sc-fing"u8, x, fy, finger);
            if (below) nameY = fy + 14;
        }
        if (Names)
        {
            h.Open(Tag.SvgText); h.Class("sc-name"u8); h.Set(Attr.X, F($"{x}")); h.Set(Attr.Y, F($"{nameY}"));
            var name = p.Pitch.Name(ref h);
            h.Text(name);
            h.Close(Tag.SvgText);
        }
    }

    private static void Rest(ref Html h, double value, bool dot, double x, double t)
    {
        var (path, dx, y) = value >= 1 ? (ScoreGlyphs.RestWhole, 15.6, t + Space + 20)
            : value >= 0.5 ? (ScoreGlyphs.RestHalf, 15.6, t + 2 * Space + 10.2)
            : value >= 0.25 ? (ScoreGlyphs.RestQuarter, 7.2, t + 2 * Space + 20)
            : (ScoreGlyphs.RestEighth, 7.2, t + 2 * Space + 20);
        Glyph(ref h, "sc-rest"u8, path, x - dx, y);
        if (dot) Dot(ref h, x + dx + 3, t + 1.5 * Space);
    }

    private static void Sign(ref Html h, ReadOnlySpan<byte> cls, ScoreAccidental sign, double x, double y)
    {
        var (path, down) = sign switch { ScoreAccidental.Sharp => (ScoreGlyphs.Sharp, 5.3), ScoreAccidental.Flat => (ScoreGlyphs.Flat, 3.4), _ => (ScoreGlyphs.Natural, 2.9) };
        h.Open(Tag.Path); h.Class(cls); h.Set(Attr.D, path); h.Set(Transform, F($"translate({x} {y + down}) scale(.75)")); h.Close(Tag.Path);
    }

    private static void Glyph(ref Html h, ReadOnlySpan<byte> cls, string path, double x, double y)
    {
        h.Open(Tag.Path); h.Class(cls); h.Set(Attr.D, path); h.Set(Transform, F($"translate({x} {y})")); h.Close(Tag.Path);
    }

    private static void PathOf(ref Html h, ReadOnlySpan<byte> cls, string d)
    {
        h.Open(Tag.Path); h.Class(cls); h.Set(Attr.D, d); h.Close(Tag.Path);
    }

    private static void Dot(ref Html h, double x, double y)
    {
        h.Open(Tag.Circle); h.Class("sc-dot"u8); h.Set(Attr.Cx, F($"{x}")); h.Set(Attr.Cy, F($"{y}")); h.Set(Attr.R, "2"); h.Close(Tag.Circle);
    }

    private static void Box(ref Html h, double x, double y, double width, double height)
    {
        h.Set(Attr.X, F($"{x}")); h.Set(Attr.Y, F($"{y}")); h.Set(Attr.Width, F($"{width}")); h.Set(Attr.Height, F($"{height}"));
    }

    private static void Words(ref Html h, ReadOnlySpan<byte> cls, double x, double y, int number)
    {
        h.Open(Tag.SvgText); h.Class(cls); h.Set(Attr.X, F($"{x}")); h.Set(Attr.Y, F($"{y}")); h.Number(number); h.Close(Tag.SvgText);
    }

    // numbers in an attribute: two places, a point, whatever the language
    private static string F(FormattableString s) =>
        string.Format(CultureInfo.InvariantCulture, s.Format, [.. s.GetArguments().Select(a => a is double d ? Math.Round(d, 2) + 0.0 : a)]);
}
