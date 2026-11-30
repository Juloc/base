namespace Base.Ui;

/// <summary>
/// One entry of a <see cref="Timeline"/>: the heading of its day, its state (<c>ok</c>, <c>warn</c> or <c>danger</c>), the title, and optionally the time, a line under the title, a quiet text block and an icon
/// (default by state: check, alert, cross). A struct, so a list of entries is one array and no object per row.
/// </summary>
public readonly record struct TimelineEntry(string Day, string State, string Title, string? Time = null, string? Meta = null, string? Body = null, string? IconName = null)
{
    /// <summary>Where the title leads (the page of the thing the entry is about): the title is then a link. The writer refuses an unsafe address.</summary>
    public string? Href { get; init; }

    /// <summary>Link buttons under the text of the card (open, retry). The array is the page's own and may be one shared <c>static</c> array when every row has the same; the writer makes nothing of its own for it.</summary>
    public TimelineAction[]? Actions { get; init; }

    /// <summary>A part that folds open under the card (the log of a run, the lines of a failure), written with the entry, hidden until it is opened (a <c>details</c> element: no script). The component is the page's: one object for an entry that has one, none for an entry that has not.</summary>
    public IComponent? Detail { get; init; }

    /// <summary>The key of the text of the fold button; default <c>timeline.details</c> ("Show the details").</summary>
    public string? DetailKey { get; init; }

    /// <summary>Whether the fold is open when the page comes.</summary>
    public bool DetailOpen { get; init; }
}

/// <summary>A link button of a timeline entry: where it leads, the key of its text, and an optional icon. A struct, so the actions of an entry are one array.</summary>
public readonly record struct TimelineAction(string Href, string LabelKey, string? IconName = null);

/// <summary>
/// A timeline (<c>timeline()</c> of 0.x): day headings and cards on a line, each with a round node that tells the state, in words for a screen reader too (colour is never the only signal). The entries come
/// in order with their day written on each; a new day starts where the day changes. They are written straight into the buffer, one after the other, so a long list allocates what a short one does (design 5.1).
/// An entry may have a title that is a link (<see cref="TimelineEntry.Href"/>), link buttons (<see cref="TimelineEntry.Actions"/>) and a folding part (<see cref="TimelineEntry.Detail"/>). What this costs: the writer
/// allocates nothing for any of it; the page allocates the array of actions of an entry that has its own (or shares one) and the component of an entry that has a detail, and nothing for an entry that has neither.
/// </summary>
public sealed class Timeline(string labelKey, IReadOnlyList<TimelineEntry> entries) : IComponent
{
    public void Write(ref Html h)
    {
        h.Use("c/Timeline.css");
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
        h.Open(Tag.Strong);
        if (e.Href is not null) { h.Open(Tag.A); h.Set(Attr.Href, e.Href); h.Text(e.Title); h.Close(Tag.A); }
        else h.Text(e.Title);
        h.Close(Tag.Strong);
        h.Open(Tag.Span); h.Class("sr-only"u8); h.T(word); h.Close(Tag.Span);
        if (e.Time is not null) { h.Open(Tag.Span); h.Class("timeline-time"u8); h.Text(e.Time); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        if (e.Meta is not null) { h.Open(Tag.Div); h.Class("timeline-meta"u8); h.Text(e.Meta); h.Close(Tag.Div); }
        if (e.Body is not null) { h.Open(Tag.Div); h.Class("timeline-body"u8); h.Text(e.Body); h.Close(Tag.Div); }
        if (e.Actions is { Length: > 0 } actions)
        {
            h.Open(Tag.Div); h.Class("timeline-actions"u8);
            for (var a = 0; a < actions.Length; a++)
            {
                h.Open(Tag.A); ButtonLook.Classes(ref h, ButtonKind.Quiet, false, false); h.Class("mini"u8); h.Set(Attr.Href, actions[a].Href);
                ButtonLook.Inside(ref h, actions[a].LabelKey, actions[a].IconName, false);
                h.Close(Tag.A);
            }
            h.Close(Tag.Div);
        }
        if (e.Detail is { } detail)
        {
            h.Open(Tag.Details); h.Class("timeline-fold"u8); if (e.DetailOpen) h.Flag(Attr.Open);
            h.Open(Tag.Summary); Icon.Write(ref h, Ic.Down, "fold-chevron"); h.Open(Tag.Span); h.T(e.DetailKey ?? "timeline.details"); h.Close(Tag.Span); h.Close(Tag.Summary);
            h.Open(Tag.Div); h.Class("timeline-fold-body"u8); detail.Write(ref h); h.Close(Tag.Div);
            h.Close(Tag.Details);
        }
        h.Close(Tag.Div);
        h.Close(Tag.Li);
    }
}
