using System.Text.RegularExpressions;

namespace Base.Accounts;

/// <summary>
/// A scope of access tokens an app declares (<c>BaseAppOptions.TokenScopes</c>, decision 1088): a key with it opens the app's doors of that scope and nothing else, not the tool door either.
/// </summary>
/// <param name="Name">The name stored with the key (small letters, digits, dash, underscore; never <see cref="Tools"/>).</param>
/// <param name="TextKey">The app's text for the small word the lists show.</param>
/// <param name="SelfService">A person may give themself such a key (<see cref="CreateOwnKey"/>).</param>
public sealed record TokenScope(string Name, string TextKey, bool SelfService)
{
    /// <summary>The scope of the tool door, the one every token has that does not say otherwise.</summary>
    public const string Tools = "tools";
}

/// <summary>The scopes of the app, checked once at the start.</summary>
public sealed partial class TokenScopes
{
    public static TokenScopes None { get; } = new([]);

    private readonly Dictionary<string, TokenScope> _byName = new(StringComparer.Ordinal);

    public TokenScopes(IReadOnlyList<TokenScope> scopes)
    {
        foreach (var scope in scopes)
            if (!Name().IsMatch(scope.Name) || scope.Name == TokenScope.Tools || !_byName.TryAdd(scope.Name, scope))
                throw new InvalidOperationException($"The token scope '{scope.Name}' is not allowed: a name of small letters, digits, dash and underscore, once, and never '{TokenScope.Tools}'.");
    }

    public IEnumerable<TokenScope> All => _byName.Values;

    public TokenScope? Find(string? name) => name is not null && _byName.TryGetValue(name, out var found) ? found : null;

    [GeneratedRegex("^[a-z][a-z0-9_-]{0,31}\\z")]
    private static partial Regex Name();
}
