using System.Text.Json;
using Base.Accounts;
using Base.Web.Settings;

namespace Base.Web;

/// <summary>Where this app reaches the hub's API and the app key it sends there (contract stage 2). The key is only ever used, never shown.</summary>
public sealed record HubConnection(string? Url, string? Key)
{
    /// <summary>Address and key are both there: the AI can be asked.</summary>
    public bool Complete => Url is not null && Key is not null;

    /// <summary>The host of the address, for a line that says where the AI is (never the key).</summary>
    public string? Host => Url is not null && Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host : null;
}

/// <summary>
/// The key store of the base (AI-01, contract stage 2 "by hand"): the address of the hub's API and the hub app key the hub made for this app (today it opens only
/// the AI; later the same key carries more scopes such as notify and bindings, so nothing here is named after the AI),
/// kept in <c>instance_settings</c> under keys that no generic rule knows, so the plain settings API can neither read nor write them (OPS-03). The key is encrypted
/// with the key that is not in the database (<see cref="SecretBox"/>), never sent to a browser, never logged and never read from the environment.
/// Calendar's own client kept the key as <c>ai.hub_url</c> and <c>ai.hub_key</c> with the same owner id: the base's migration <c>web/004</c> renames those rows,
/// so an app that had that client keeps its key when it switches to this one.
/// </summary>
public sealed class HubKeyStore(SettingsStore store, SecretBox box)
{
    public const string UrlKey = "hub.api_url", KeyKey = "hub.app_key";

    // the key is bound to this fixed owner id, so it cannot be moved to another row of the table
    private static readonly Guid KeyOwner = new("3f6c2c4a-5f0e-4f4b-9d5e-0b0a4f1c7a12");

    private static string? Text(IReadOnlyDictionary<string, string> all, string key) =>
        all.TryGetValue(key, out var json) && JsonDocument.Parse(json).RootElement is { ValueKind: JsonValueKind.String } e ? e.GetString() : null;

    public async Task<HubConnection> GetAsync(CancellationToken ct = default)
    {
        var all = await store.GetInstanceAsync(ct);
        string? key = null;
        if (Text(all, KeyKey) is { Length: > 0 } sealedKey)
        {
            try { key = box.Decrypt(Convert.FromBase64String(sealedKey), KeyOwner); }
            catch (FormatException) { /* damaged: as if not set */ }
        }
        return new HubConnection(Text(all, UrlKey), key);
    }

    /// <summary>
    /// Saves the address and, when given, a new key. The two are separate steps on purpose: the address comes first (typed by hand), the key after it
    /// (pasted by hand today; later handed over by the hub when the administrator links the app by signing in there). A key belongs to the hub that made it:
    /// when the address changes and no new key comes with it, the stored key is forgotten, so it never travels to another address.
    /// </summary>
    public async Task SaveAsync(string url, string? newKey, CancellationToken ct = default)
    {
        var current = await GetAsync(ct);
        await store.SetInstanceAsync(UrlKey, JsonSerializer.Serialize(url), ct);
        if (newKey is not null) await SaveKeyAsync(newKey, ct);
        else if (current.Url != url) await store.DeleteInstanceAsync(KeyKey, ct);
    }

    /// <summary>Stores a new key for the address that is set (a key without an address is no connection).</summary>
    public Task SaveKeyAsync(string key, CancellationToken ct = default) =>
        store.SetInstanceAsync(KeyKey, JsonSerializer.Serialize(Convert.ToBase64String(box.Encrypt(key, KeyOwner))), ct);

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await store.DeleteInstanceAsync(UrlKey, ct);
        await store.DeleteInstanceAsync(KeyKey, ct);
    }

    /// <summary>The address as typed, without a trailing <c>/api/ai/v1</c> (the form the hub shows for its AI gateway), checked like the sign-in's (https, http only for this machine).</summary>
    public static string? NormalizeUrl(string? input)
    {
        var text = (input ?? "").Trim().TrimEnd('/');
        if (text.EndsWith("/api/ai/v1", StringComparison.OrdinalIgnoreCase)) text = text[..^"/api/ai/v1".Length];
        return HubUrl.Normalize(text);
    }

    /// <summary>A key as the hub gives it: 8 to 300 characters, no space or control character.</summary>
    public static bool KeyOk(string key) => key.Length is >= 8 and <= 300 && !key.Any(c => char.IsControl(c) || char.IsWhiteSpace(c));
}
