namespace Base.Ui;

/// <summary>
/// A keyboard of real buttons (decision 914): <paramref name="white"/> white keys from the white key <paramref name="from"/> (<c>C3</c>) up, with the black keys between them, as deep as a real one. Each button carries <c>data-k</c> (the midi number)
/// and its name for a screen reader. The states are classes, set by the server from the collections or by a script of the app: <c>down</c> (pressed), <c>next</c> (to be played; with <c>left</c> for the left hand) and <c>bad</c> (wrong). The finger of a key is a
/// <c>span.pk-finger</c>. No script of its own: what a press does is the app's.
/// </summary>
public sealed class PianoKeys(string from = "C3", int white = 15) : IComponent
{
    private static readonly Attr DataK = Attr.Data("k");

    public bool Names { get; init; } = true;
    public IReadOnlyCollection<int> Pressed { get; init; } = [];
    public IReadOnlyCollection<int> NextRight { get; init; } = [];
    public IReadOnlyCollection<int> NextLeft { get; init; } = [];
    public IReadOnlyCollection<int> Wrong { get; init; } = [];

    /// <summary>The finger number shown on a key, by midi number.</summary>
    public IReadOnlyDictionary<int, int>? Fingers { get; init; }

    /// <summary>The name of the group for a screen reader.</summary>
    public string LabelKey { get; init; } = "pianokeys.label";

    /// <summary>The midi numbers of the keys from left to right, black keys between their white neighbours.</summary>
    internal static IReadOnlyList<int> Keys(string from, int white)
    {
        var first = ScorePitch.Parse(from);
        if (first.Alter != 0 || white is < 1 or > 52) throw new ArgumentException("A keyboard starts on a white key and has 1 to 52 white keys.");
        var keys = new List<int>();
        for (var midi = first.Midi; white > 0; midi++)
        {
            keys.Add(midi);
            if (ScorePitch.OfMidi(midi).Alter == 0) white--;
        }
        return keys;
    }

    public void Write(ref Html h)
    {
        var keys = Keys(from, white);
        h.Open(Tag.Div); h.Class("pk"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, LabelKey);
        for (var i = 0; i < keys.Count; i++)
        {
            h.Open(Tag.Div); h.Class("pk-slot"u8);
            Key(ref h, keys[i], black: false);
            if (i + 1 < keys.Count && ScorePitch.OfMidi(keys[i + 1]).Alter != 0) Key(ref h, keys[++i], black: true);
            h.Close(Tag.Div);
        }
        h.Close(Tag.Div);
    }

    private void Key(ref Html h, int midi, bool black)
    {
        var pitch = ScorePitch.OfMidi(midi);
        h.Open(Tag.Button); h.Class(black ? "pk-b"u8 : "pk-w"u8);
        if (Pressed.Contains(midi)) h.Class("down"u8);
        var left = NextLeft.Contains(midi);
        if (left || NextRight.Contains(midi)) h.Class("next"u8);
        if (left) h.Class("left"u8);
        if (Wrong.Contains(midi)) h.Class("bad"u8);
        h.Set(Attr.Type, "button"); h.Set(DataK, midi.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var name = (black ? pitch with { Alter = 0 } : pitch).Name(ref h);
        if (black) h.AttrT(Attr.AriaLabel, "pianokeys.sharp", ("name", name)); else h.Set(Attr.AriaLabel, name);
        if (!black && Names) { h.Open(Tag.Span); h.Class("pk-name"u8); h.Set(Attr.AriaHidden, "true"); h.Text(name); h.Close(Tag.Span); }
        if (Fingers is not null && Fingers.TryGetValue(midi, out var finger)) { h.Open(Tag.Span); h.Class("pk-finger"u8); h.Number(finger); h.Close(Tag.Span); }
        h.Close(Tag.Button);
    }
}
