namespace Base.Ui;

/// <summary>A part of a page. It writes itself into the writer; it awaits nothing and reads no data (the page loaded it before).</summary>
public interface IComponent
{
    void Write(ref Html h);
}

/// <summary>A text, encoded.</summary>
public sealed class Text(string value) : IComponent
{
    public void Write(ref Html h) => h.Text(value);
}

/// <summary>A text of the page by key, in the language of the request.</summary>
public sealed class T(string key) : IComponent
{
    public void Write(ref Html h) => h.T(key);
}

/// <summary>
/// An element with attributes and children, for the frame of a page (a tree of a few dozen objects). What repeats, such as the rows of a list,
/// does not become a tree: it is written by a component over rows (see <see cref="Table{TRow}"/>).
/// </summary>
public sealed class El(Tag tag, params IComponent[] children) : IComponent
{
    private readonly List<string> _classes = [];
    private (Attr Attr, string Value)[] _attrs = [];
    private IComponent[] _children = children;

    public El Class(string name)
    {
        _classes.Add(name);
        return this;
    }

    public El Set(Attr attr, string value)
    {
        _attrs = [.. _attrs, (attr, value)];
        return this;
    }

    public El Add(params IComponent[] more)
    {
        _children = [.. _children, .. more];
        return this;
    }

    public void Write(ref Html h)
    {
        h.Open(tag);
        for (var i = 0; i < _classes.Count; i++) h.Class(_classes[i]);
        foreach (var (attr, value) in _attrs) h.Set(attr, value);
        if (tag.IsVoid) { h.Close(tag); return; }
        foreach (var child in _children) child.Write(ref h);
        h.Close(tag);
    }
}

/// <summary>The cell of a column: writes the content of one cell straight into the writer. Make it <c>static</c>, so a row costs no object.</summary>
public delegate void Cell<in TRow>(ref Html h, TRow row);

/// <summary>A column: the key of its header text, and how a row writes its cell.</summary>
public readonly record struct Column<TRow>(string HeaderKey, Cell<TRow> Write);

/// <summary>
/// A table over rows. It holds the rows and the columns and writes every row straight into the writer: no object is made per row or cell,
/// so a list of 200 rows allocates what a list of 2 does. Without rows it writes an empty state instead of a table (LIST-02).
/// On a narrow screen each row becomes a small card (<c>cards</c>, MOBILE-02); the label of each cell is its header.
/// </summary>
public sealed class Table<TRow>(IReadOnlyList<TRow> rows, Column<TRow>[] columns, string emptyKey) : IComponent
{
    public void Write(ref Html h)
    {
        if (rows.Count == 0)
        {
            h.Open(Tag.Div); h.Class("empty"u8);
            h.Open(Tag.P); h.Class("empty-text"u8); h.T(emptyKey); h.Close(Tag.P);
            h.Close(Tag.Div);
            return;
        }
        h.Open(Tag.Div); h.Class("table-wrap"u8);
        h.Open(Tag.Table); h.Class("table"u8); h.Class("cards"u8);
        h.Open(Tag.Thead); h.Open(Tag.Tr);
        for (var c = 0; c < columns.Length; c++)
        {
            h.Open(Tag.Th); h.Set(Attr.Scope, "col"); h.T(columns[c].HeaderKey); h.Close(Tag.Th);
        }
        h.Close(Tag.Tr); h.Close(Tag.Thead);
        h.Open(Tag.Tbody);
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            h.Open(Tag.Tr);
            for (var c = 0; c < columns.Length; c++)
            {
                h.Open(Tag.Td);
                h.AttrT(Attr.DataLabel, columns[c].HeaderKey);
                columns[c].Write(ref h, row);
                h.Close(Tag.Td);
            }
            h.Close(Tag.Tr);
        }
        h.Close(Tag.Tbody); h.Close(Tag.Table); h.Close(Tag.Div);
    }
}
