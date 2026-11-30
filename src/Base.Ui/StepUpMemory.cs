using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Ui;

/// <summary>
/// What a person typed into a form when its post was answered with "confirm it is you first" (AUTH-15), kept for the round trip through the confirm page, so the form is not empty when they come back (and when they cancel).
/// Where it lives: in the memory of this server process only, never in the address, a cookie or the browser's storage, and never written to a log or the database. Whose it is: bound to the session (a second session, or a person who
/// signs in again, finds nothing) and to the address of the page. How long: ten minutes, and taken once (the next visit of that page by that session removes it). How much: at most 30 fields of 2000 characters, and the whole
/// memory is capped, so a caller cannot grow it by repeating posts. What is never kept: a field whose name says it is secret (a password, a key, a token, a code, a proof, ...: <see cref="IsSecret"/>), and the token of the form. A control that shows no
/// value (<c>NoEcho</c>, a password box) would not write a kept value back either. The person types a secret again; the pages that ask for one say so before they ask.
/// </summary>
internal sealed partial class StepUpMemory(TimeProvider? clock = null)
{
    internal static readonly TimeSpan Life = TimeSpan.FromMinutes(10);
    internal const int MaxFields = 30, MaxLength = 2000, MaxEntries = 1000;

    private readonly ConcurrentDictionary<(Guid Session, string Path), (DateTimeOffset Until, Dictionary<string, string> Values)> _kept = new();

    [GeneratedRegex("pass|pwd|secret|token|key|code|proof|pin|otp|totp|cred|private|auth|cvv|iban|ssn|recover|backup|seed|mnemonic|signature|bearer|session|cookie|salt", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretName();

    /// <summary>Whether a field of this name might hold a secret: it is never kept.</summary>
    internal static bool IsSecret(string name) => name.StartsWith('_') || SecretName().IsMatch(name);

    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    /// <summary>Keeps the fields of a post that may be kept, for this session and this page. Nothing is kept when no field qualifies.</summary>
    public void Keep(Guid session, string path, IFormCollection form)
    {
        var values = new Dictionary<string, string>();
        foreach (var (name, raw) in form)
        {
            if (values.Count >= MaxFields) break;
            if (IsSecret(name) || name.Length > 100 || raw.Count != 1 || raw[0] is not { } text || text.Length > MaxLength) continue;
            values[name] = text;
        }
        if (values.Count == 0) return;
        var now = Now;
        if (_kept.Count >= MaxEntries)
        {
            foreach (var (key, entry) in _kept) if (entry.Until <= now) _kept.TryRemove(key, out _);
            if (_kept.Count >= MaxEntries) return;                          // still full of live entries: this one is not kept, the form is simply empty after the round trip
        }
        _kept[(session, path)] = (now + Life, values);
    }

    /// <summary>The kept fields of this session and page, once; null when there are none or they are too old.</summary>
    public FormData? Take(Guid session, string path)
    {
        if (!_kept.TryRemove((session, path), out var entry) || entry.Until <= Now) return null;
        return new FormData(new FormCollection(entry.Values.ToDictionary(v => v.Key, v => new StringValues(v.Value))));
    }

    internal int Count => _kept.Count;
}
