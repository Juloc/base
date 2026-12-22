using System.Globalization;

namespace Base.Ui;

/// <summary>
/// A time of day as a list of the times the app offers and "Other time" with a free minute (decision 935), no script: the free field shows when "Other time" is chosen (the stylesheet). It posts <c>name</c> (<c>HH:mm</c>, empty for none, or
/// <see cref="Other"/>) and <c>name_other</c>; the page reads both with <see cref="Read"/>. <see cref="NoneKey"/> is the first entry ("All day"); null leaves it out.
/// </summary>
public sealed class TimePick(string name, string labelKey, FormState state, IReadOnlyList<TimeOnly> times, string start = "") : IComponent
{
    /// <summary>The value of the list that means "the time in the other field".</summary>
    public const string Other = "other";

    /// <summary>The text of the empty entry at the head of the list; null: none, a time must be chosen.</summary>
    public string? NoneKey { get; init; } = "timepick.none";

    /// <summary>The chosen time of a post as <c>HH:mm</c>; empty for none; null when it is no time of day (the page shows its error).</summary>
    public static string? Read(FormData form, string name)
    {
        var value = form.Get(name);
        if (value == Other) value = form.Get(name + "_other");
        if (value.Length == 0) return "";
        return TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? value : null;
    }

    public void Write(ref Html h)
    {
        var id = "f-" + name;
        var error = state.Error(name);
        var chosen = state.ValueIn(h.FormId, name, start);
        var offered = times.Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture)).ToList();
        // a time that is not in the list (the value the thing has, or what a failed post kept) stands in the free field
        var free = chosen == Other ? state.ValueIn(h.FormId, name + "_other", "") : chosen.Length > 0 && !offered.Contains(chosen) ? chosen : "";
        if (free.Length > 0) chosen = Other;
        FieldFrame.Begin(ref h, error);
        h.Open(Tag.Label); h.Set(Attr.For, id); h.T(labelKey); h.Close(Tag.Label);
        h.Open(Tag.Div); h.Class("timepick"u8);
        h.Open(Tag.Select); h.Class("select"u8); h.Set(Attr.Id, id); h.Set(Attr.NameOf, name);
        if (error is not null && state.ClaimFocus()) h.Flag(Attr.Autofocus);
        FieldFrame.Described(ref h, id, null, error);
        if (NoneKey is not null) { h.Open(Tag.Option); h.Set(Attr.Value, ""); if (chosen.Length == 0) h.Flag(Attr.Selected); h.T(NoneKey); h.Close(Tag.Option); }
        foreach (var time in offered)
        {
            h.Open(Tag.Option); h.Set(Attr.Value, time); if (time == chosen) h.Flag(Attr.Selected); h.T("timepick.at", ("time", time)); h.Close(Tag.Option);
        }
        h.Open(Tag.Option); h.Set(Attr.Value, Other); if (chosen == Other) h.Flag(Attr.Selected); h.T("timepick.other"); h.Close(Tag.Option);
        h.Close(Tag.Select);
        h.Open(Tag.Input); h.Class("input"u8); h.Set(Attr.Type, "time"); h.Set(Attr.NameOf, name + "_other"); h.Set(Attr.Value, free); h.AttrT(Attr.AriaLabel, "timepick.other");
        h.Close(Tag.Div);
        FieldFrame.End(ref h, id, null, error);
    }
}
