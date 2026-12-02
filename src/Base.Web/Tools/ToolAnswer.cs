using System.Text.Json;
using System.Text.Json.Nodes;

namespace Base.Web;

/// <summary>What was made of the answer of a tool: the text, how many values were removed, and whether the text was cut.</summary>
internal readonly record struct ToolText(string Text, int Removed, bool Cut);

/// <summary>
/// The last step before the answer of a tool leaves the app (TOOL-05, the limits of the tool door): anything shaped like a key, a token or a password is taken out, and the text is cut to a size. A model must never be handed a secret a service happened to
/// carry, and an answer is never unbounded. This is a net, not the way a service keeps its secrets: a service that shows one is marked <c>Secret</c> and is never a tool (TOOL-04).
/// <list type="bullet">
/// <item>By NAME: a member called <c>password</c>, <c>passwd</c>, <c>secret</c>, <c>credential</c> or <c>authorization</c> (anywhere in the name), or ending in <c>token</c>, <c>key</c> or <c>cookie</c> (one or many; case and the signs between words do not matter: <c>api_key</c>, <c>apiKey</c>, <c>sessionTokens</c>). Its value, whatever it is, becomes <c>"[removed]"</c>. This takes more than it must (<c>monkey</c>): too much is the safe side.</item>
/// <item>By SHAPE: a text value that is a token of this family (<c>bat_</c>), a JWT, a PEM block, a <c>Bearer</c> header, or a long run of letters, digits and <c>+/=_-</c> with no space and the high entropy of random bytes (32 characters or more, at least 3.5 bits a character, and not a Guid). A Guid, a date and a title with spaces stay, and so does the cursor of a list under the name <c>next</c>, <c>nextCursor</c>, <c>cursor</c> or <c>after</c> (<see cref="Base.Core.Page{T}.Next"/> is 43 characters of base 64 and has the entropy of one, and a model that cannot read it back cannot turn the page): the name decides there, the shape is not looked at.</item>
/// </list>
/// </summary>
internal static class ToolAnswer
{
    public const string Removed = "[removed]";
    private const int MaxDepth = 32;
    private const int LongestRun = 200_000;

    private static readonly string[] Anywhere = ["password", "passwd", "passphrase", "secret", "credential", "authorization"];
    private static readonly string[] Endings = ["token", "tokens", "key", "keys", "cookie", "cookies", "apikey", "apikeys"];

    /// <summary>Whether a member name is one of a secret (see the class).</summary>
    public static bool SecretName(string name)
    {
        Span<char> flat = name.Length <= 128 ? stackalloc char[128] : new char[name.Length];
        var n = 0;
        foreach (var c in name) if (char.IsAsciiLetterOrDigit(c)) flat[n++] = char.ToLowerInvariant(c);
        var s = flat[..n];
        foreach (var a in Anywhere) if (s.Contains(a, StringComparison.Ordinal)) return true;
        foreach (var e in Endings) if (s.EndsWith(e, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>The names under which a text is a cursor of a list (see the class): its shape is not asked about, its name still is.</summary>
    private static bool CursorName(string name) => name.Equals("next", StringComparison.OrdinalIgnoreCase) || name.Equals("nextCursor", StringComparison.OrdinalIgnoreCase)
        || name.Equals("cursor", StringComparison.OrdinalIgnoreCase) || name.Equals("after", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a text value is shaped like a secret (see the class).</summary>
    public static bool SecretShape(string v)
    {
        if (v.Length < 20) return false;
        if (v.StartsWith("bat_", StringComparison.Ordinal) || v.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || v.Contains("-----BEGIN ", StringComparison.Ordinal)) return true;
        if (v.StartsWith("eyJ", StringComparison.Ordinal) && v.Count(c => c == '.') == 2 && v.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) return true;
        if (v.Length < 32 || v.Length > LongestRun) return false;
        foreach (var c in v) if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=' or '_' or '-')) return false;
        if (Guid.TryParse(v, out _)) return false;
        return Entropy(v) >= 3.5;
    }

    /// <summary>The Shannon entropy of a text, in bits a character.</summary>
    internal static double Entropy(string v)
    {
        var counts = new Dictionary<char, int>();
        foreach (var c in v) counts[c] = counts.GetValueOrDefault(c) + 1;
        var h = 0d;
        foreach (var n in counts.Values) { var p = (double)n / v.Length; h -= p * Math.Log2(p); }
        return h;
    }

    /// <summary>The value cleaned of what looks like a secret, and how many values were taken out (the value itself is changed in place and returned).</summary>
    public static JsonNode? Filter(JsonNode? node, out int removed)
    {
        removed = 0;
        return Walk(node, 0, ref removed);
    }

    private static JsonNode? Walk(JsonNode? node, int depth, ref int removed)
    {
        switch (node)
        {
            case null: return null;
            case JsonObject o:
                if (depth >= MaxDepth) { removed++; return JsonValue.Create(Removed); }
                foreach (var name in o.Select(p => p.Key).ToArray())
                {
                    var child = o[name];
                    if (child is null) continue;
                    if (SecretName(name)) { o[name] = JsonValue.Create(Removed); removed++; continue; }
                    if (CursorName(name) && child is JsonValue { } cursor && cursor.TryGetValue<string>(out var text) && text.Length <= 1000) continue;
                    var clean = Walk(child, depth + 1, ref removed);
                    if (!ReferenceEquals(clean, child)) o[name] = clean;          // a node that is already in the tree cannot be put in again
                }
                return o;
            case JsonArray a:
                if (depth >= MaxDepth) { removed++; return JsonValue.Create(Removed); }
                for (var i = 0; i < a.Count; i++)
                {
                    var child = a[i];
                    var clean = Walk(child, depth + 1, ref removed);
                    if (!ReferenceEquals(clean, child)) a[i] = clean;
                }
                return a;
            case JsonValue v when v.TryGetValue<string>(out var s):
                if (SecretShape(s)) { removed++; return JsonValue.Create(Removed); }
                return v;
            default: return node;
        }
    }

    /// <summary>The text of an answer: filtered, then cut to <paramref name="maxChars"/> (never in the middle of a character).</summary>
    public static ToolText Text(JsonNode? value, int maxChars)
    {
        var clean = Filter(value, out var removed);
        var text = clean is null ? "null" : clean.ToJsonString(Plain);
        if (text.Length <= maxChars) return new ToolText(text, removed, false);
        var end = maxChars;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return new ToolText(text[..end], removed, true);
    }

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
