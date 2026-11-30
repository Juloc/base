using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace Base.Ui;

/// <summary>
/// The writer of a page: a <c>ref struct</c> over the answer's buffer, UTF-8 from the start. Text is encoded straight into the buffer (no string is built to
/// be written), tags and attribute names are values made once, an address is checked where it is set. Nothing here uses LINQ or an iterator.
/// A start tag stays open while attributes are added; the next content, tag or end closes it.
/// </summary>
public ref struct Html
{
    private static readonly System.Buffers.SearchValues<char> Special = System.Buffers.SearchValues.Create("&<>\"'");
    private static readonly byte[] Amp = "&amp;"u8.ToArray(), Lt = "&lt;"u8.ToArray(), Gt = "&gt;"u8.ToArray(), Quot = "&quot;"u8.ToArray(), Apos = "&#39;"u8.ToArray();

    private readonly IBufferWriter<byte> _w;
    private readonly TextSet _texts;
    private bool _inTag;
    private bool _classOpen, _classDone;

    /// <param name="formToken">The session's token for plain forms (SEC-04): the <c>Form</c> component writes it into its hidden field. Null on a page without a session.</param>
    public Html(IBufferWriter<byte> writer, TextSet texts, string? formToken = null)
    {
        _w = writer;
        _texts = texts;
        FormToken = formToken;
    }

    public readonly string? FormToken { get; }

    public readonly TextSet Texts => _texts;

    // ---- elements ----

    /// <summary>Starts an element; add attributes, then content. A void element (such as <c>input</c>) ends by itself.</summary>
    public void Open(Tag tag)
    {
        EndStart();
        Put(tag.Open);
        _inTag = true;
    }

    /// <summary>Ends an element. For a void element it only ends its start tag.</summary>
    public void Close(Tag tag)
    {
        EndStart();
        if (!tag.IsVoid) Put(tag.Close);
    }

    private void EndStart()
    {
        if (!_inTag) return;
        EndClass();
        Put(">"u8);
        _inTag = false;
        _classDone = false;
    }

    private void EndClass()
    {
        if (!_classOpen) return;
        Put("\""u8);
        _classOpen = false;
        _classDone = true;
    }

    // ---- attributes ----

    /// <summary>Adds a class. Class names only add up: call it for each name, one after the other, before other attributes.</summary>
    public void Class(ReadOnlySpan<byte> name)
    {
        StartClass();
        Put(name);
    }

    /// <summary>The same for a name that is a string (encoded).</summary>
    public void Class(string name)
    {
        StartClass();
        EncodeText(name);
    }

    private void StartClass()
    {
        if (!_inTag) throw new InvalidOperationException("Class needs an open start tag.");
        if (_classOpen) { Put(" "u8); return; }
        if (_classDone) throw new InvalidOperationException("Class names must be added together, before other attributes.");
        Put(" class=\""u8);
        _classOpen = true;
    }

    public void Set(Attr attr, string value)
    {
        BeforeAttr();
        if (attr.IsUrl) { Put(attr.Prefix); WriteUrl(value); }
        else { Put(attr.Prefix); EncodeText(value); }
        Put("\""u8);
    }

    /// <summary>An attribute whose value is a text of the page, already encoded at start.</summary>
    public void AttrT(Attr attr, string key)
    {
        BeforeAttr();
        Put(attr.Prefix);
        Put(_texts.Get(key));
        Put("\""u8);
    }

    /// <summary>An attribute without a value (<c>disabled</c>).</summary>
    public void Flag(Attr attr)
    {
        BeforeAttr();
        Put(attr.Bare);
    }

    private void BeforeAttr()
    {
        if (!_inTag) throw new InvalidOperationException("An attribute needs an open start tag.");
        EndClass();
    }

    // ---- content ----

    /// <summary>Text, encoded (&amp; &lt; &gt; &quot; &#39;).</summary>
    public void Text(string value)
    {
        EndStart();
        EncodeText(value);
    }

    public void Text(ReadOnlySpan<char> value)
    {
        EndStart();
        EncodeText(value);
    }

    /// <summary>A text of the page by key, in the language of the request; encoded once at start.</summary>
    public void T(string key)
    {
        EndStart();
        Put(_texts.Get(key));
    }

    /// <summary>A text of the page with numbers in it: <c>{n}</c> in the text is replaced by the value named <c>n</c> (the text keeps its place in the translation).</summary>
    public void T(string key, params ReadOnlySpan<(string Name, int Value)> values)
    {
        EndStart();
        PutFilled(_texts.Get(key), values);
    }

    /// <summary>An attribute whose value is a text of the page with numbers in it (see <see cref="T(string, ReadOnlySpan{ValueTuple{string, int}})"/>).</summary>
    public void AttrT(Attr attr, string key, params ReadOnlySpan<(string Name, int Value)> values)
    {
        BeforeAttr();
        Put(attr.Prefix);
        PutFilled(_texts.Get(key), values);
        Put("\""u8);
    }

    /// <summary>A text of the page with one place for a word of the page itself (<c>{name}</c> in the text): the value is encoded.</summary>
    public void T(string key, string name, string value)
    {
        EndStart();
        var marker = Encoding.ASCII.GetBytes("{" + name + "}");
        var rest = _texts.Get(key).AsSpan();
        for (var at = rest.IndexOf(marker); at >= 0; at = rest.IndexOf(marker))
        {
            Put(rest[..at]);
            EncodeText(value);
            rest = rest[(at + marker.Length)..];
        }
        Put(rest);
    }

    private readonly void PutFilled(byte[] text, ReadOnlySpan<(string Name, int Value)> values)
    {
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            var open = rest.IndexOf((byte)'{');
            var close = open < 0 ? -1 : rest[open..].IndexOf((byte)'}');
            if (open < 0 || close < 0) { Put(rest); return; }
            var name = Encoding.ASCII.GetString(rest.Slice(open + 1, close - 1));
            var found = false;
            foreach (var (n, v) in values)
            {
                if (n != name) continue;
                Put(rest[..open]);
                var span = _w.GetSpan(16);
                if (!Utf8Formatter.TryFormat(v, span, out var written)) throw new InvalidOperationException("number");
                _w.Advance(written);
                found = true;
                break;
            }
            if (!found) throw new KeyNotFoundException($"The text has the placeholder '{{{name}}}' and no value was given for it.");
            rest = rest[(open + close + 1)..];
        }
    }

    public void Number(int value)
    {
        EndStart();
        var span = _w.GetSpan(16);
        if (!Utf8Formatter.TryFormat(value, span, out var n)) throw new InvalidOperationException("number");
        _w.Advance(n);
    }

    /// <summary>A moment as <c>yyyy-MM-dd HH:mm</c> in UTC. A zone comes with the person's settings later.</summary>
    public void Moment(DateTimeOffset value)
    {
        EndStart();
        var span = _w.GetSpan(24);
        if (!value.UtcDateTime.TryFormat(span, out var n, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)) throw new InvalidOperationException("moment");
        _w.Advance(n);
    }

    /// <summary>Bytes the framework itself made (an encoded text, a finished fragment). Never bytes that came from a person.</summary>
    internal void Raw(ReadOnlySpan<byte> bytes)
    {
        EndStart();
        Put(bytes);
    }

    // ---- addresses ----

    /// <summary>Checks an address: relative (not starting with // or a backslash), http, https or mailto. Anything else is refused (SEC-02).</summary>
    public static bool IsSafeUrl(ReadOnlySpan<char> url)
    {
        foreach (var c in url) if (c < 0x20 || c == 0x7f) return false;
        var s = url.TrimStart(' ');
        if (s.Length == 0) return true;
        if (s[0] == '\\' || (s.Length > 1 && s[0] == '/' && (s[1] == '/' || s[1] == '\\'))) return false;
        var colon = s.IndexOf(':');
        if (colon < 0) return true;
        var stop = s.IndexOfAny('/', '?', '#');
        if (stop >= 0 && stop < colon) return true; // the colon belongs to the path or query, so it is a relative address
        var scheme = s[..colon];
        return scheme.Equals("http", StringComparison.OrdinalIgnoreCase) || scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase);
    }

    private void WriteUrl(string url)
    {
        if (!IsSafeUrl(url)) throw new ArgumentException("The address has a scheme that is not allowed here (only relative, http, https and mailto).", nameof(url));
        EncodeText(url);
    }

    // ---- bytes ----

    private readonly void Put(ReadOnlySpan<byte> bytes)
    {
        var span = _w.GetSpan(bytes.Length);
        bytes.CopyTo(span);
        _w.Advance(bytes.Length);
    }

    private readonly void EncodeText(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            var i = text.IndexOfAny(Special);
            var chunk = i < 0 ? text : text[..i];
            if (!chunk.IsEmpty)
            {
                var span = _w.GetSpan(Encoding.UTF8.GetMaxByteCount(chunk.Length));
                _w.Advance(Encoding.UTF8.GetBytes(chunk, span));
            }
            if (i < 0) return;
            Put(text[i] switch { '&' => Amp, '<' => Lt, '>' => Gt, '"' => Quot, _ => Apos });
            text = text[(i + 1)..];
        }
    }

    /// <summary>Encodes a text to a finished byte array (used once at start for the texts; not for the write path).</summary>
    internal static byte[] EncodeToBytes(string text)
    {
        var buffer = new ArrayBufferWriter<byte>(text.Length * 2);
        new Html(buffer, TextSet.Empty).EncodeText(text);
        return buffer.WrittenSpan.ToArray();
    }
}
