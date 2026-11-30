namespace Base.Ui;

/// <summary>
/// One entry of a <see cref="Timeline"/>: the heading of its day, its state (<c>ok</c>, <c>warn</c> or <c>danger</c>), the title, and optionally the time, a line under the title, a quiet text block and an icon
/// (default by state: check, alert, cross). A struct, so a list of entries is one array and no object per row.
/// </summary>
public readonly record struct TimelineEntry(string Day, string State, string Title, string? Time = null, string? Meta = null, string? Body = null, string? IconName = null);

/// <summary>
/// A timeline (<c>timeline()</c> of 0.x): day headings and cards on a line, each with a round node that tells the state, in words for a screen reader too (colour is never the only signal). The entries come
/// in order with their day written on each; a new day starts where the day changes. They are written straight into the buffer, one after the other, so a long list allocates what a short one does (design 5.1).
/// </summary>
public sealed class Timeline(string labelKey, IReadOnlyList<TimelineEntry> entries) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("timeline"u8); h.Set(Attr.Role, "list"); h.AttrT(Attr.AriaLabel, labelKey);
        string? day = null;
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (day is null || !string.Equals(day, e.Day, StringComparison.Ordinal))
            {
                if (day is not null) { h.Close(Tag.Ol); h.Close(Tag.Div); }
                day = e.Day;
                h.Open(Tag.Div); h.Class("timeline-day"u8); h.Set(Attr.Role, "listitem");
                h.Open(Tag.H3); h.Class("timeline-heading"u8); h.Text(day); h.Close(Tag.H3);
                h.Open(Tag.Ol); h.Class("timeline-items"u8);
            }
            Item(ref h, e);
        }
        if (day is not null) { h.Close(Tag.Ol); h.Close(Tag.Div); }
        h.Close(Tag.Div);
    }

    private static void Item(ref Html h, in TimelineEntry e)
    {
        var (icon, word) = e.State switch
        {
            "ok" => (Ic.Check, "timeline.ok"),
            "warn" => (Ic.Alert, "timeline.warn"),
            "danger" => (Ic.X, "timeline.danger"),
            _ => throw new ArgumentException("A timeline entry has no state '" + e.State + "' (ok, warn or danger)."),
        };
        h.Open(Tag.Li); h.Class("timeline-item"u8); h.Class(e.State);
        h.Open(Tag.Span); h.Class("timeline-node"u8); Icon.Write(ref h, e.IconName ?? icon); h.Close(Tag.Span);
        h.Open(Tag.Div); h.Class("timeline-card"u8);
        h.Open(Tag.Div); h.Class("timeline-top"u8);
        h.Open(Tag.Strong); h.Text(e.Title); h.Close(Tag.Strong);
        h.Open(Tag.Span); h.Class("sr-only"u8); h.T(word); h.Close(Tag.Span);
        if (e.Time is not null) { h.Open(Tag.Span); h.Class("timeline-time"u8); h.Text(e.Time); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        if (e.Meta is not null) { h.Open(Tag.Div); h.Class("timeline-meta"u8); h.Text(e.Meta); h.Close(Tag.Div); }
        if (e.Body is not null) { h.Open(Tag.Div); h.Class("timeline-body"u8); h.Text(e.Body); h.Close(Tag.Div); }
        h.Close(Tag.Div);
        h.Close(Tag.Li);
    }
}
