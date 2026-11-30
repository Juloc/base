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
    private (Attr Attr, string? Value)[] _attrs = [];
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

    /// <summary>An attribute without a value (<c>required</c>).</summary>
    public El Flag(Attr attr)
    {
        _attrs = [.. _attrs, (attr, null)];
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
        foreach (var (attr, value) in _attrs)
        {
            if (value is null) h.Flag(attr);
            else h.Set(attr, value);
        }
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

/// <summary>
/// A drawn icon from the parts of a glyph (the format of <c>ui/icons.js</c>: <c>path</c>, <c>circle</c>, <c>ellipse</c> and <c>rect</c> elements on a 24 px grid, drawn with the
/// current colour). The markup is read once, in the constructor, into elements with attributes of a fixed set; anything else in it is an error of the code. The icon sprite of the
/// base (step 4) replaces the few uses so far.
/// </summary>
public sealed partial class Glyph : IComponent
{
    private static readonly Dictionary<string, Attr> Allowed = new[] { "d", "cx", "cy", "r", "rx", "ry", "x", "y", "width", "height" }.ToDictionary(n => n, Attr.Of, StringComparer.Ordinal);

    [System.Text.RegularExpressions.GeneratedRegex("""<(?<tag>path|circle|ellipse|rect)\b(?<attrs>[^>]*?)/?>""")]
    private static partial System.Text.RegularExpressions.Regex Element();

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<name>[a-z]+)=""(?<value>[^""]*)""")]
    private static partial System.Text.RegularExpressions.Regex Attribute();

    private readonly (Tag Tag, string? Class, (Attr Attr, string Value)[] Attrs)[] _parts;

    public Glyph(string markup)
    {
        var parts = new List<(Tag, string?, (Attr, string)[])>();
        foreach (System.Text.RegularExpressions.Match m in Element().Matches(markup))
        {
            var tag = m.Groups["tag"].Value switch { "path" => Tag.Path, "circle" => Tag.Circle, "ellipse" => Tag.Ellipse, _ => Tag.Rect };
            string? cls = null;
            var attrs = new List<(Attr, string)>();
            foreach (System.Text.RegularExpressions.Match a in Attribute().Matches(m.Groups["attrs"].Value))
            {
                var name = a.Groups["name"].Value;
                if (name == "class") cls = a.Groups["value"].Value is "d" or "f" ? a.Groups["value"].Value : throw new ArgumentException("A glyph part has a class other than d or f.", nameof(markup));
                else attrs.Add((Allowed.TryGetValue(name, out var attr) ? attr : throw new ArgumentException($"A glyph part has the attribute '{name}', which is not allowed.", nameof(markup)), a.Groups["value"].Value));
            }
            parts.Add((tag, cls, [.. attrs]));
        }
        if (parts.Count == 0) throw new ArgumentException("A glyph has at least one part.", nameof(markup));
        _parts = [.. parts];
    }

    /// <summary>The triangle with the exclamation mark: a notice that needs attention.</summary>
    public static readonly Glyph Alert = new("""<path class="f" d="M12 4 2.5 20h19z"/><path d="M12 10v4M12 17h.01"/>""");

    public void Write(ref Html h)
    {
        h.Open(Tag.Svg); h.Class("icon"u8); h.Set(Attr.Viewbox, "0 0 24 24"); h.Set(Attr.AriaHidden, "true"); h.Set(Attr.Focusable, "false");
        foreach (var (tag, cls, attrs) in _parts)
        {
            h.Open(tag);
            if (cls is not null) h.Class(cls);
            foreach (var (attr, value) in attrs) h.Set(attr, value);
            h.Close(tag);
        }
        h.Close(Tag.Svg);
    }
}

/// <summary>A message that stays in the page. <paramref name="kind"/> is <c>danger</c>, <c>warn</c>, <c>ok</c> or empty for a quiet note; a danger notice is announced at once (<c>role="alert"</c>).</summary>
public sealed class Notice(string kind, params IComponent[] content) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("notice"u8); if (kind.Length > 0) h.Class(kind); h.Set(Attr.Role, kind == "danger" ? "alert" : "note");
        Glyph.Alert.Write(ref h);
        h.Open(Tag.Div); h.Class("notice-text"u8);
        foreach (var c in content) c.Write(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
    }
}

/// <summary>The marker of a setup in steps: <c>n</c> of <c>of</c> bars are filled (SHELL-style progress of the door).</summary>
public sealed class Steps(int n, int of) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("steps"u8); h.Set(Attr.Role, "img"); h.AttrT(Attr.AriaLabel, "steps.label", ("n", n), ("of", of));
        for (var i = 0; i < of; i++)
        {
            h.Open(Tag.I); if (i < n) h.Class("on"u8);
            h.Close(Tag.I);
        }
        h.Close(Tag.Div);
    }
}

/// <summary>A field the person does not see: a value that travels with the form (where to go next, which step this is). Never a secret of the session, which <see cref="Form"/> writes itself.</summary>
public sealed class HiddenField(string name, string value) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, value);
    }
}

/// <summary>A link that looks like a quiet text button. <paramref name="href"/> must be an address the writer accepts.</summary>
public sealed class QuietLink(string href, string labelKey) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.A); h.Class("quiet"u8); h.Set(Attr.Href, href); h.T(labelKey); h.Close(Tag.A);
    }
}

/// <summary>A link that looks like a button (a way back, a way on that needs no form). <paramref name="href"/> must be an address the writer accepts.</summary>
public sealed class LinkButton(string href, string labelKey, bool primary = false) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.A); h.Class("btn"u8); h.Class(primary ? "primary"u8 : "ghost"u8); h.Set(Attr.Href, href); h.T(labelKey); h.Close(Tag.A);
    }
}
