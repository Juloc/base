using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Microsoft.Extensions.Logging;

namespace Base.Web;

/// <summary>What <c>install.json</c> holds when it is exactly what the installer writes: <c>{hub, origin, code}</c>, each checked (<see cref="InstallRules"/>).</summary>
internal sealed record InstallFile(string Hub, string Origin, string Code);

/// <summary>The pure checks of the install link (decision 370): no database, no network, no file.</summary>
internal static class InstallRules
{
    public const string FileName = "install.json", CodePrefix = "jos_inst_";
    public const int MaxFileBytes = 4096;

    /// <summary>The time the whole exchange may take, so the start of an app never hangs on a hub that does not answer.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    /// <summary>
    /// A lowercase https origin and nothing else: the scheme, the host and a port that is not the default one, in exactly the spelling a browser sends in <c>Origin</c>. No path (not even a slash), query, fragment or user; ASCII only; and what the
    /// address checks of connect refuse (a final dot, a zone id, a host of digits that is no address) is refused here too.
    /// </summary>
    public static bool PlainHttpsOrigin(string? s) =>
        s is { Length: > 8 and <= 200 } && s.All(c => c is > ' ' and < '\u007f') && s == s.ToLowerInvariant() && s.StartsWith("https://", StringComparison.Ordinal)
        && Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == "https" && u.UserInfo.Length == 0 && u.Query.Length == 0 && u.Fragment.Length == 0 && s == u.GetLeftPart(UriPartial.Authority)
        && ConnectRules.UriProblem(s) is null;

    /// <summary>The code of the installer: <c>jos_inst_</c> and 256 random bits in a plain alphabet; the length is bounded, and no other character may stand in a log, a body or a file.</summary>
    public static bool CodeShape(string? code) =>
        code is { Length: >= 20 and <= 200 } && code.StartsWith(CodePrefix, StringComparison.Ordinal) && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    /// <summary>The file, or the reason it is refused (a fixed word: never a value of the file).</summary>
    public static (InstallFile? File, string? Why) Read(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, "not an object");
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String || p.Name is not ("hub" or "origin" or "code")) return (null, "not exactly hub, origin and code");
                if (!found.TryAdd(p.Name, p.Value.GetString()!)) return (null, "a name twice");
            }
            if (found.Count != 3) return (null, "not exactly hub, origin and code");
            var (hub, origin, code) = (found["hub"], found["origin"], found["code"]);
            if (!PlainHttpsOrigin(hub)) return (null, "hub is not a lowercase https origin");
            if (!PlainHttpsOrigin(origin)) return (null, "origin is not a lowercase https origin");
            if (hub == origin) return (null, "hub and origin are the same");
            if (!CodeShape(code)) return (null, "code has not the shape of an install code");
            return (new InstallFile(hub, origin, code), null);
        }
        catch (JsonException) { return (null, "not JSON"); }
    }
}

/// <summary>
/// The install link at the first start (decision 370, the hub's contract 5.2): an app that JulOS's Docker app installs finds <c>install.json</c> in its data folder (<c>BASE_DATA</c>), links itself to the hub with the code in it and so needs no
/// code typed by anybody. The file is read and then DELETED at once, whatever follows, so a code never stays on disk. It is used only for an app that is still fresh (no account, no hub setting, no connection) and only when it is exactly
/// <c>{hub, origin, code}</c> with two lowercase https origins that differ and a code of the shape the hub makes. The exchange is the connect exchange with <c>grant: "install"</c> through the same guarded connection, no key marker, no Bearer, at most
/// fifteen seconds; the answer is used only when its <c>base</c> and the sign-in client's issuer are the hub that was named and it carries a real key (a kept key is refused). What it made is written by the one place that connect uses
/// (<see cref="ConnectWriter"/>) in ONE transaction that checks the app is still fresh, and ends with a line <c>connect.install</c> in the history (the hub's origin and the rights, never the code or a key). Any failure is a warning without the code and leaves
/// the app as a fresh installation: the setup code still works. The first person who signs in through the hub with the role <c>admin</c> becomes the administrator (AUTH-09).
/// </summary>
public sealed class InstallLink(string dataDir, DataSources data, AppConnectionStore store, HubKeyStore hubKeys, HubSettingsStore hubSettings, HubDirectory directory, ConnectClient client, AuditStore audit, ILogger<InstallLink> log)
{
    /// <summary>The audit event of a link made at start.</summary>
    public const string Event = "connect.install";

    private const string TakenSql =
        "select exists (select 1 from users) or exists (select 1 from app_connections) or exists (select 1 from instance_settings where starts_with(key, 'hub.'))";

    /// <summary>What the start does: nothing when there is no file. Never throws.</summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        try { await RunCoreAsync(ct); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // the type only: the text of an exception may carry what was being handled
            log.LogWarning("The install link failed ({Kind}); this app starts as a fresh installation.", e.GetType().Name);
        }
    }

    private async Task RunCoreAsync(CancellationToken ct)
    {
        var path = Path.Combine(dataDir, InstallRules.FileName);
        var info = new FileInfo(path);
        if (!info.Exists && info.LinkTarget is null) return;
        string? text = null, refused = null;
        if (info.LinkTarget is not null || info.Length > InstallRules.MaxFileBytes) refused = "not a plain small file";
        else
        {
            try { text = await File.ReadAllTextAsync(path, ct); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { refused = "cannot be read"; }
        }
        // deleted at once, whatever follows: a code never stays on disk; when it cannot be deleted it is not used either
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.LogWarning("{File} could not be deleted, so it is not used.", InstallRules.FileName);
            return;
        }
        InstallFile? file = null;
        if (refused is null) (file, refused) = InstallRules.Read(text!);
        if (file is null) { log.LogWarning("{File} is refused: {Why}.", InstallRules.FileName, refused); return; }

        if (await data.Write.ScalarAsync<bool>(TakenSql, ct)) { log.LogWarning("{File} is not used: this app has an account or a connection already.", InstallRules.FileName); return; }

        var exchanged = await client.InstallAsync(file.Hub, file.Code, file.Origin, InstallRules.Limit, ct);
        if (!exchanged.Ok) { log.LogWarning("The install link was not accepted by {Hub} ({Outcome}); this app starts as a fresh installation.", file.Hub, ConnectOutcome.Of(exchanged.Error!)); return; }
        var answer = exchanged.Value;
        // what is stored is bound to the hub that was named: the key, the sign-in and every server call go where the installer said, not where an answer says
        var bad = answer.KeyKept ? "a kept key" : ConnectRules.OriginOf(answer.Base) != file.Hub ? "base is not the hub"
            : answer.SignIn is not null && ConnectRules.OriginOf(answer.SignIn.Issuer) != file.Hub ? "sign-in issuer is not the hub"
            : answer.Ai is { } ai && (ai.KeyKept || ConnectRules.UriProblem(ai.Base) is not null) ? "AI link not usable" : null;
        if (bad is not null) { log.LogWarning("The answer of {Hub} is not used ({Why}); this app starts as a fresh installation.", file.Hub, bad); return; }

        var scopes = answer.Scopes.Distinct(StringComparer.Ordinal).ToArray();
        var signin = scopes.Contains("signin", StringComparer.Ordinal) ? answer.SignIn : null;
        var linkedAi = scopes.Contains("ai", StringComparer.Ordinal) ? answer.Ai : null;
        var done = CancellationToken.None;         // from here the key exists at the hub and was shown to nobody else: a stop of the host does not cut the storing
        await using var tx = await SqlTx.BeginAsync(data.Write, done);
        try
        {
            // the app must still be fresh (checked again inside the transaction, so nothing a person did meanwhile is overwritten)
            if ((await tx.QueryAsync(TakenSql, r => r.GetBoolean(0), done)).FirstOrDefault())
            {
                await tx.RollbackAsync();
                log.LogWarning("The install link of {Hub} was not stored: this app is no longer fresh.", file.Hub);
                return;
            }
            var none = new HubConnection(null, null);
            var write = new ConnectWrite(file.Hub, ConnectionKind.Hub, AskRules.NameOf(answer.Base), answer, scopes, signin?.Issuer, signin?.ClientId, linkedAi?.Base, ConnectRules.Hash(answer.Key!), linkedAi is null ? null : ConnectRules.Hash(linkedAi.Key!),
                signin, linkedAi, AskedAi: false, Previous: null, Current: none, Own: none, Cfg: new HubConfig(null, null, null, false, null), LinkedBy: null);
            await ConnectWriter.WriteAsync(store, hubKeys, hubSettings, tx, write, done);
            await audit.AddAsync(tx, "install", Event, null, $"{file.Hub} scopes={string.Join(",", scopes)}{(signin is null ? "" : " signin")}{(linkedAi is null ? "" : " ai=" + AskRules.NameOf(linkedAi.Base))}", done);
            await tx.CommitAsync(done);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            await tx.RollbackAsync();
            log.LogWarning("The install link of {Hub} could not be stored ({Kind}); this app starts as a fresh installation.", file.Hub, e.GetType().Name);
            return;
        }
        // the sign-in button reads the hub's settings from memory: tell it, after the commit
        await hubSettings.RefreshAsync(done);
        directory.Forget();
        log.LogInformation("Linked to {Hub} by the install link. The first person who signs in there as an administrator becomes this app's administrator.", file.Hub);
    }
}
