using System.Globalization;
using Base.Service;

namespace Base.Ui;

/// <summary>One day of <see cref="DayColumns"/>: the day, the app's cards for it and a short note in its head ("Practice"; words of the data).</summary>
public readonly record struct DayColumn(DateOnly Day, IReadOnlyList<IComponent> Items, string? Note = null);

/// <summary>
/// A row of days (decision 935): any number, equal width and height, each on the inset ground with the app's own cards in it. Today has the accent line and says so, past days are quieter, days without entries quiet. Where the
/// room is narrow (a phone) the days stand below each other and the empty ones are left out. No script.
/// </summary>
public sealed class DayColumns(IReadOnlyList<DayColumn> days, DateOnly today) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("daycols-box"u8);
        h.Open(Tag.Ul); h.Class("daycols"u8);
        foreach (var d in days)
        {
            h.Open(Tag.Li); h.Class("daycol"u8);
            if (d.Day == today) h.Class("today"u8);
            if (d.Day < today) h.Class("past"u8);
            if (d.Items.Count == 0) h.Class("empty-day"u8);
            h.Open(Tag.H3); h.Class("col-head"u8); if (d.Day == today) h.Set(Attr.AriaCurrent, "date");
            h.Open(Tag.Span); h.Class("col-name"u8);
            h.Open(Tag.B); h.T("fmt.weekday." + (((int)d.Day.DayOfWeek + 6) % 7 + 1).ToString(CultureInfo.InvariantCulture)); h.Close(Tag.B);
            h.Text(" ");
            h.T("daycols.date", ("day", d.Day.Day.ToString(CultureInfo.InvariantCulture)), ("month", System.Text.Encoding.UTF8.GetString(h.Texts.Get("fmt.month." + d.Day.Month.ToString(CultureInfo.InvariantCulture)))));
            h.Close(Tag.Span);
            if (d.Note is { } note) { h.Open(Tag.Small); h.Text(note); h.Close(Tag.Small); }
            if (d.Day == today) { h.Open(Tag.Small); h.Class("col-today"u8); h.T("day.today"); h.Close(Tag.Small); }
            h.Close(Tag.H3);
            ColumnItems.Write(ref h, d.Items);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ul);
        h.Close(Tag.Div);
    }
}

/// <summary>A group of <see cref="GroupColumns"/> (a subject, a project): its name, the app's cards, a picture of this server and a short count in words.</summary>
public sealed record ColumnGroup(string Name, IReadOnlyList<IComponent> Items)
{
    /// <summary>A small picture in the head: a path of this server (the check of <see cref="AppLead"/>).</summary>
    public string? Picture { get; init; }

    /// <summary>The line under the name ("2 open"), words of the data.</summary>
    public string? Count { get; init; }
}

/// <summary>
/// Columns for any groups (decision 935): as many as fit the width, up to the whole window, each on the inset ground with a head of picture, name and count and the app's own cards. A group without entries is quiet, and left
/// out where the room is narrow (a phone). No script.
/// </summary>
public sealed class GroupColumns(IReadOnlyList<ColumnGroup> groups) : IComponent
{
    public void Write(ref Html h)
    {
        foreach (var g in groups)
            if (g.Picture is not null && !RequestChecks.IsOwnImagePath(g.Picture)) throw new ArgumentException("A picture of a group is a path of this server.", nameof(groups));
        h.Open(Tag.Div); h.Class("daycols-box"u8);
        h.Open(Tag.Ul); h.Class("groupcols"u8);
        foreach (var g in groups)
        {
            h.Open(Tag.Li); h.Class("daycol"u8); if (g.Items.Count == 0) h.Class("empty-day"u8);
            h.Open(Tag.H3); h.Class("col-head"u8);
            if (g.Picture is { } picture) { h.Open(Tag.Img); h.Set(Attr.Src, picture); h.Set(Attr.Alt, ""); }
            h.Open(Tag.Span); h.Class("col-name"u8);
            h.Open(Tag.B); h.Text(g.Name); h.Close(Tag.B);
            if (g.Count is { } count) { h.Open(Tag.Small); h.Text(count); h.Close(Tag.Small); }
            h.Close(Tag.Span);
            h.Close(Tag.H3);
            ColumnItems.Write(ref h, g.Items);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ul);
        h.Close(Tag.Div);
    }
}

internal static class ColumnItems
{
    public static void Write(ref Html h, IReadOnlyList<IComponent> items)
    {
        if (items.Count == 0) return;
        h.Open(Tag.Ul); h.Class("col-items"u8);
        foreach (var item in items) { h.Open(Tag.Li); item.Write(ref h); h.Close(Tag.Li); }
        h.Close(Tag.Ul);
    }
}
