namespace Base.Ui;

/// <summary>The cell of a column: writes the content of one cell straight into the writer. Make it <c>static</c>, so a row costs no object.</summary>
public delegate void Cell<in TRow>(ref Html h, TRow row);

/// <summary>Sets the address a cell links to (<c>h.SetUrl(Attr.Href, "/items/", row.Id)</c>), straight into the writer. Make it <c>static</c> too.</summary>
public delegate void RowLink<in TRow>(ref Html h, TRow row);

/// <summary>From which width of its own panel a column shows (a container query, as in 0.x: <c>m</c> 800 px, <c>l</c> 1000 px, <c>xl</c> 1200 px); below 640 px the rows have two lines.</summary>
public enum ColumnFrom { Always, M, L, Xl }

/// <summary>
/// A column: the key of its header text, and how a row writes its cell. <see cref="Link"/> turns the cell into a link to the row's page; <see cref="From"/> shows the column only from a width on;
/// <see cref="End"/> aligns numbers to the right; <see cref="PhoneHide"/> keeps a column out of the second line of a phone row. The first column is the title of a phone row, the others its second line.
/// </summary>
public readonly record struct Column<TRow>(string HeaderKey, Cell<TRow> Write)
{
    public RowLink<TRow>? Link { get; init; }
    public ColumnFrom From { get; init; }
    public bool End { get; init; }
    public bool PhoneHide { get; init; }
}

/// <summary>
/// A table over rows, in the markup of the 0.x <c>table()</c> (<c>panel table-panel</c>, <c>table rich</c>), so the same stylesheet draws it. It holds the rows and the columns and writes every row straight
/// into the writer: no object and no string is made per row or cell, so a list of 200 rows allocates what a list of 2 does. Without rows it writes an empty state instead of a table (LIST-02).
/// On a narrow panel each row becomes two lines (MOBILE-02): the first cell, and under it the other columns. An action cell holds the row buttons of <see cref="RowAction"/>.
/// No sorting, no choosing and no folding rows yet: those need script (step 5).
/// </summary>
public sealed class Table<TRow>(IReadOnlyList<TRow> rows, Column<TRow>[] columns, string emptyKey) : IComponent
{
    /// <summary>What the table is, for a screen reader (a text key).</summary>
    public string? LabelKey { get; init; }

    /// <summary>Writes the row buttons of a row (<see cref="RowAction"/>); the column has no header text but "Actions" for a screen reader.</summary>
    public Cell<TRow>? Actions { get; init; }

    /// <summary>What stands in place of the table when there is no row (an <see cref="EmptyState"/>); the plain text of <c>emptyKey</c> when null.</summary>
    public IComponent? Empty { get; init; }

    private static ReadOnlySpan<byte> FromClass(ColumnFrom from) => from switch { ColumnFrom.M => "t-from-m"u8, ColumnFrom.L => "t-from-l"u8, ColumnFrom.Xl => "t-from-xl"u8, _ => default };

    public void Write(ref Html h)
    {
        if (rows.Count == 0)
        {
            if (Empty is not null) { Empty.Write(ref h); return; }
            h.Open(Tag.Div); h.Class("empty"u8);
            h.Open(Tag.P); h.Class("empty-text"u8); h.T(emptyKey); h.Close(Tag.P);
            h.Close(Tag.Div);
            return;
        }
        h.Open(Tag.Div); h.Class("panel"u8); h.Class("table-panel"u8);
        h.Open(Tag.Div); h.Class("table-wrap"u8);
        h.Open(Tag.Table); h.Class("table"u8); h.Class("rich"u8);
        if (LabelKey is not null) h.AttrT(Attr.AriaLabel, LabelKey);
        h.Open(Tag.Thead); h.Open(Tag.Tr);
        for (var c = 0; c < columns.Length; c++)
        {
            var col = columns[c];
            h.Open(Tag.Th);
            if (c == 0) h.Class("c-title"u8);
            if (col.End) h.Class("r"u8);
            if (col.PhoneHide) h.Class("m-hide"u8);
            if (c > 0) { var from = FromClass(col.From); if (!from.IsEmpty) h.Class(from); }
            h.Set(Attr.Scope, "col"); h.T(col.HeaderKey); h.Close(Tag.Th);
        }
        if (Actions is not null)
        {
            h.Open(Tag.Th); h.Class("c-act"u8); h.Set(Attr.Scope, "col");
            h.Open(Tag.Span); h.Class("sr-only"u8); h.T("table.actions"); h.Close(Tag.Span);
            h.Close(Tag.Th);
        }
        h.Close(Tag.Tr); h.Close(Tag.Thead);
        h.Open(Tag.Tbody);
        for (var r = 0; r < rows.Count; r++) WriteRow(ref h, rows[r]);
        h.Close(Tag.Tbody); h.Close(Tag.Table); h.Close(Tag.Div); h.Close(Tag.Div);
    }

    private void WriteRow(ref Html h, TRow row)
    {
        h.Open(Tag.Tr); h.Class("t-row"u8);
        for (var c = 0; c < columns.Length; c++)
        {
            var col = columns[c];
            h.Open(Tag.Td);
            if (c == 0) h.Class("c-title"u8); else h.Class("c-col"u8);
            if (col.End) h.Class("r"u8);
            // on a two-line row the other columns stand in the second line of the first cell, so their own cells are hidden there
            if (c > 0) h.Class("m-hide"u8);
            if (c > 0) { var from = FromClass(col.From); if (!from.IsEmpty) h.Class(from); }
            if (c == 0)
            {
                h.Open(Tag.Div); h.Class("t-name"u8);
                h.Open(Tag.Span); h.Class("t-text"u8);
                WriteCell(ref h, col, row, withLink: true);
                h.Close(Tag.Span);
                h.Close(Tag.Div);
                WriteSecondLine(ref h, row);
            }
            else WriteCell(ref h, col, row, withLink: true);
            h.Close(Tag.Td);
        }
        if (Actions is not null)
        {
            h.Open(Tag.Td); h.Class("c-act"u8);
            h.Open(Tag.Div); h.Class("t-acts"u8);
            Actions(ref h, row);
            h.Close(Tag.Div);
            h.Close(Tag.Td);
        }
        h.Close(Tag.Tr);
    }

    private static void WriteCell(ref Html h, Column<TRow> col, TRow row, bool withLink)
    {
        if (withLink && col.Link is { } link) { h.Open(Tag.A); link(ref h, row); col.Write(ref h, row); h.Close(Tag.A); }
        else col.Write(ref h, row);
    }

    private void WriteSecondLine(ref Html h, TRow row)
    {
        var opened = false;
        for (var c = 1; c < columns.Length; c++)
        {
            if (columns[c].PhoneHide) continue;
            if (!opened) { h.Open(Tag.Div); h.Class("t-sub-m"u8); opened = true; }
            h.Open(Tag.Span);
            WriteCell(ref h, columns[c], row, withLink: false);
            h.Close(Tag.Span);
        }
        if (opened) h.Close(Tag.Div);
    }
}

/// <summary>The kind of a row button: the next step as a tonal text button, or a quiet icon button (danger tints it).</summary>
public enum RowKind { Main, Quiet, Danger }

/// <summary>
/// The small buttons of a row (<c>btn mini</c>), written straight into the action cell: a link to another page, or a small form that posts. The address is made of a fixed start, the id of the row and a
/// fixed end, so nothing is built per row. On a phone only the main action stays beside the row; the quiet ones are reached on the row's own page.
/// </summary>
public static class RowAction
{
    private static void Look(ref Html h, RowKind kind)
    {
        h.Class("btn"u8); h.Class("mini"u8);
        if (kind != RowKind.Main) { h.Class("quiet"u8); h.Class("icon-only"u8); }
        if (kind == RowKind.Danger) h.Class("danger-ink"u8);
    }

    private static void Inside(ref Html h, RowKind kind, string labelKey, string icon)
    {
        if (kind != RowKind.Main) { h.AttrT(Attr.AriaLabel, labelKey); h.AttrT(Attr.Title, labelKey); }
        Icon.Write(ref h, icon);
        if (kind == RowKind.Main) h.T(labelKey);
    }

    /// <summary>A button that leads to another page (a way to the row's edit page).</summary>
    public static void Link(ref Html h, string start, Guid id, string end, string labelKey, string icon, RowKind kind = RowKind.Quiet)
    {
        h.Open(Tag.A); Look(ref h, kind); h.SetUrl(Attr.Href, start, id, end);
        Inside(ref h, kind, labelKey, icon);
        h.Close(Tag.A);
    }

    /// <summary>
    /// A button that posts a small form (a tick that marks a row done). <paramref name="name"/> and <paramref name="value"/> are posted with it, and <paramref name="next"/> is where the page
    /// returns to afterwards (the page the person is on, kept as it is, so the list does not jump).
    /// </summary>
    public static void Post(ref Html h, string start, Guid id, string end, string labelKey, string icon, RowKind kind, string name, string value, string next)
    {
        Form.Begin(ref h, "", start, id, end);
        h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, "next"); h.Set(Attr.Value, next);
        h.Open(Tag.Button); Look(ref h, kind); h.Set(Attr.Type, "submit"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, value);
        Inside(ref h, kind, labelKey, icon);
        h.Close(Tag.Button);
        h.Close(Tag.Form);
    }
}
