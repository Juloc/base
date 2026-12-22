namespace Base.Ui;

/// <summary>How a measure went.</summary>
public enum MeasureState { None, Ok, Late }

/// <summary>One measure of <see cref="MeasureKeys"/>: where a press leads, how it went, whether it is the one being played and whether it is in the range in practice.</summary>
public sealed record MeasureKey(int Number, string Href, MeasureState State = MeasureState.None, bool Current = false, bool InRange = true);

/// <summary>
/// The row of measure numbers (decision 915): each a link (practise this measure), coloured by how it went and ringed when it is the one being played; measures outside the range in practice are faded. A script of the app sets the same classes:
/// <c>ok</c>, <c>late</c>, <c>cur</c>, <c>in</c>.
/// </summary>
public sealed class MeasureKeys(IReadOnlyList<MeasureKey> measures) : IComponent
{
    /// <summary>The name of the row for a screen reader.</summary>
    public string LabelKey { get; init; } = "measurekeys.label";

    public void Write(ref Html h)
    {
        h.Open(Tag.Nav); h.Class("mkeys"u8); h.AttrT(Attr.AriaLabel, LabelKey);
        foreach (var m in measures)
        {
            h.Open(Tag.A); h.Class("mk"u8);
            if (m.InRange) h.Class("in"u8);
            if (m.State == MeasureState.Ok) h.Class("ok"u8);
            if (m.State == MeasureState.Late) h.Class("late"u8);
            if (m.Current) h.Class("cur"u8);
            h.Set(Attr.Href, m.Href); if (m.Current) h.Set(Attr.AriaCurrent, "true");
            h.AttrT(Attr.Title, "measurekeys.only", ("n", m.Number));
            h.AttrT(Attr.AriaLabel, m.State switch { MeasureState.Ok => "measurekeys.ok", MeasureState.Late => "measurekeys.late", _ => "measurekeys.only" }, ("n", m.Number));
            h.Number(m.Number);
            h.Close(Tag.A);
        }
        h.Close(Tag.Nav);
    }
}
