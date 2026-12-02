using Base.Accounts;
using Base.Core;
using Base.Service;

namespace Base.Web;

/// <summary>What the person typed to start a connect: the granter's address, what kind of granter it is (<see cref="ConnectionKind"/>, the person's choice, never guessed from an answer), the rights asked and this app's own address as the browser reached it.</summary>
public sealed record ConnectStartInput(string Granter, string Kind, string[] Scopes, string Origin);

/// <summary>Where the person goes on to: the consent page of the granter, with everything the protocol needs in its address.</summary>
public sealed record ConnectStarted(string Url);

/// <summary>What came back to <c>/connect/back</c>: each field as the address carried it (null: not given or given twice), and this app's address as the browser reached it.</summary>
public sealed record ConnectBackInput(string? Code, string? State, string? Iss, string? Error, string Origin);

/// <summary>What a connect made, for the page that says so.</summary>
public sealed record ConnectDone(string Name, string Kind, string[] Scopes, bool SignIn, bool Ai);

/// <summary>Unlink here: <see cref="Remote"/> says what the granter was told (<c>revoked</c>, <c>gone</c>: it did not know the key any more, <c>none</c>: no key was left to send, <c>skipped</c>: the person chose to forget without telling it).</summary>
public sealed record ForgetInput(Guid Id, string Remote);

/// <summary>What the page of the asking half shows: the connections of this app.</summary>
public sealed record AskView(IReadOnlyList<ConnectionRow> Connections);

internal static class AskRules
{
    /// <summary>The rights the hub (JulOS) knows and a person may ask for from this app.</summary>
    public static readonly string[] HubScopes = ["ai", "signin"];

    public static readonly string[] RemoteWords = ["revoked", "gone", "none", "skipped"];

    public const int MaxScopes = 10;

    /// <summary>The rights asked of another app: a plain list of names (comma, semicolon or space between), each a scope name (<see cref="ConnectRules.ScopeNameOk"/>), at most ten.</summary>
    public static string[] Split(string? text) =>
        [.. (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];

    /// <summary>The host of an address, for a name to show (the granter gives none).</summary>
    public static string NameOf(string origin) => Uri.TryCreate(origin, UriKind.Absolute, out var u) ? u.Authority : origin;
}

/// <summary>The connections this app has made, never with a key. One read.</summary>
public sealed class ReadConnectAsk : Service<None, AskView>
{
    public override ServiceInfo Info => new(Op.Read, BasePermissions.Settings, Area.Admin);

    protected override async ValueTask<Result<AskView>> Run(Call<None> c) =>
        new AskView(await c.Sql.QueryAsync(AppConnectionStore.ListSql, AppConnectionStore.Read, c.Ct));
}

/// <summary>
/// Starts a connect (CONTRACT-03, the asking half): makes the state and the code verifier (256 random bits each), keeps them on the server (the state as a hash, the verifier sealed) bound to this session and this person for ten minutes and
/// once, and answers the address of the granter's consent page to go on to. A dangerous step (AUTH-15): it points the app's key, and for the hub its sign-in, at another server, so a fresh proof is asked for and USED UP by it (a stolen session
/// cannot start one). The granter's address is checked like the hub's (https, http only for this machine); this app's own address must be https or this machine as well, since the granter sends its code back there.
/// </summary>
public sealed class BeginConnectAsk(AppConnectionStore store, AppInfo info, AppRoles roles, AuditStore audit) : Service<ConnectStartInput, ConnectStarted>
{
    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings, Area.Admin) { StepUp = "connect.ask", SpendsProof = true };

    /// <summary>The path the granter sends the person back to: fixed for the app, so a granter that remembers a return address (CONTRACT-03) never sees it change.</summary>
    public const string ReturnPath = "/connect/back";

    protected override Error? Validate(ConnectStartInput input)
    {
        if (!ConnectionKind.Known(input.Kind)) return Error.Invalid("linkto.kind", "Choose the hub or another app.");
        // the address the person goes on to must be one the page that moves on takes (https, or http to this machine by its name or address): a name that only ends in .localhost is not
        if (HubUrl.Normalize(input.Granter) is not { } granter || ConnectRules.UriProblem(granter) is not null) return ConnectionRules.Wrong("granter", "linkto.url", "The address must be https (http only for this machine), without path.");
        if (input.Kind == ConnectionKind.Hub)
        {
            if (input.Scopes.Length == 0 || !input.Scopes.All(s => AskRules.HubScopes.Contains(s, StringComparer.Ordinal))) return ConnectionRules.Wrong("want_signin", "linkto.want", "Ask for at least one right: AI or sign-in.");
        }
        else if (input.Scopes.Length is 0 or > AskRules.MaxScopes || !input.Scopes.All(ConnectRules.ScopeNameOk)) return ConnectionRules.Wrong("scopes", "linkto.scopes", "Name one to ten rights: letters, digits, dot, dash, underscore.");
        if (ConnectRules.IssProblem(ConnectRules.OriginOf(input.Origin)) is not null) return Error.Invalid("connect.insecure", "Connect needs this app to be reached over https.");
        return null;
    }

    protected override async ValueTask<Result<ConnectStarted>> Run(Call<ConnectStartInput> c)
    {
        var own = ConnectRules.OriginOf(c.In.Origin)!;
        var granter = ConnectRules.OriginOf(HubUrl.Normalize(c.In.Granter))!;
        if (granter == own) return ConnectionRules.Wrong("granter", "linkto.self", "That is this app itself.");
        var ret = ConnectRules.Canonical(own + ReturnPath);
        if (ret is null || ConnectRules.UriProblem(ret) is not null) return Error.Invalid("connect.insecure", "Connect needs this app to be reached over https.");

        var state = ConnectRules.NewState();
        var verifier = ConnectRules.NewVerifier();
        await store.AddAskAsync(c.Tx, c.UserId, c.Caller.SessionId, ConnectRules.Hash(state), verifier, granter, c.In.Kind, c.In.Scopes, ret, c.Ct);

        var fields = new List<(string, string?)>
        {
            ("app", ConnectRules.NameProblem(info.Name) is null ? info.Name.Trim() : null), ("return", ret), ("want", string.Join(",", c.In.Scopes)), ("state", state),
            ("code_challenge", ConnectRules.S256(verifier)), ("code_challenge_method", "S256"),
        };
        // the extras of the hub (JulOS): the addresses its sign-in needs, the same this app's sign-in through the hub uses, and the roles of this app; only when the sign-in is asked for
        if (c.In.Kind == ConnectionKind.Hub && c.In.Scopes.Contains("signin", StringComparer.Ordinal))
        {
            fields.Add(("signin_redirect", own + HubPaths.Callback));
            fields.Add(("signin_post_logout", own + HubPaths.SignedOut));
            fields.Add(("signin_backchannel_logout", own + HubPaths.BackChannelLogout));
            fields.Add(("signin_roles", string.Join(",", roles.All.Select(r => r.Key))));
        }
        await audit.AddAsync(c.Tx, c.Caller.Name, "connect.link.start", c.Client.Address, $"{c.In.Kind} {granter} want={string.Join(",", c.In.Scopes)}", c.Ct);
        return new ConnectStarted(ConnectRules.WithQuery(granter + "/connect", [.. fields]));
    }
}

/// <summary>
/// The way back of a connect (<c>GET /connect/back</c>, CONTRACT-03): takes the ask of the state (this session, this person, ten minutes, once; the row is gone after it, whatever follows), compares <c>iss</c> with the exact origin the person
/// was sent to (RFC 9207: a code is never given to another granter), then exchanges the code server to server and stores what came back. Only what was asked for is stored. For the hub that is the key and its address (<c>hub.api_url</c>,
/// <c>hub.app_key</c>), the sign-in client and the AI's own connection (<c>ai.*</c>); for another app, a connection with its key sealed (<see cref="AppConnections"/>). Every step is a line in the history, never the state, a code, a verifier or a key.
/// Execute: it calls another server and the stores own their statements (a comment for the budget, PERF-02).
/// </summary>
public sealed class FinishConnectAsk(AppConnectionStore store, ConnectClient client, HubKeyStore hubKeys, HubSettingsStore hubSettings, HubDirectory directory, AuditStore audit) : Service<ConnectBackInput, ConnectDone>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings, Area.Admin);

    private static Error Fail(string outcome, string message) => new(ErrorKind.Conflict, ConnectOutcome.Prefix + outcome, message);

    protected override async ValueTask<Result<ConnectDone>> Run(Call<ConnectBackInput> c)
    {
        var who = c.Caller.Name;
        var ip = c.Client.Address;
        var @in = c.In;
        var ask = ConnectRules.StateShape(@in.State) ? await store.TakeAskAsync(ConnectRules.Hash(@in.State!), c.Caller.SessionId, c.UserId, c.Ct) : null;
        if (ask is null)
        {
            await audit.AddAsync(who, "connect.link.failed", ip, "no open ask (ran out, used or not yours)", c.Ct);
            return Fail(ConnectOutcome.Expired, "This link has expired. Please connect again.");
        }
        async ValueTask<Result<ConnectDone>> Failed(string outcome, string message, string why)
        {
            await audit.AddAsync(who, "connect.link.failed", ip, $"{ask.Granter} {why}", c.Ct);
            return Fail(outcome, message);
        }
        // RFC 9207: the issuer must be the exact origin this person was sent to, so a code is never sent to the wrong granter
        if (!string.Equals(@in.Iss, ask.Granter, StringComparison.Ordinal)) return await Failed(ConnectOutcome.Mixup, "The answer did not come from the app you asked.", "issuer differs");
        // the answer must arrive where the ask began (the origin of the return address): another address of this app has not got the session of the start
        if (ConnectRules.OriginOf(@in.Origin) != ConnectRules.OriginOf(ask.ReturnUri)) return await Failed(ConnectOutcome.Origin, "The answer came to another address of this app.", "back at another address");
        if (@in.Error is not null)
        {
            await audit.AddAsync(who, "connect.link.back", ip, $"{ask.Granter} {(@in.Error == "access_denied" ? "denied" : "error")}", c.Ct);
            return Fail(@in.Error == "access_denied" ? ConnectOutcome.Denied : ConnectOutcome.GranterError, "The other app did not connect.");
        }
        if (!ConnectRules.TokenShape(@in.Code)) return await Failed(ConnectOutcome.Invalid, "The answer has no code.", "no code");
        await audit.AddAsync(who, "connect.link.back", ip, $"{ask.Granter} code", c.Ct);

        var exchanged = await client.ExchangeAsync(ask.Granter, @in.Code!, ask.Verifier, ask.ReturnUri, c.Ct);
        if (!exchanged.Ok) return await Failed(ConnectOutcome.Of(exchanged.Error!), exchanged.Error!.Message, $"exchange {ConnectOutcome.Of(exchanged.Error)}");
        var answer = exchanged.Value;
        var wantSignIn = ask.Want.Contains("signin", StringComparer.Ordinal);
        var wantAi = ask.Want.Contains("ai", StringComparer.Ordinal);
        var name = AskRules.NameOf(answer.Base);
        string? issuer = null, aiBase = null;

        if (ask.Kind == ConnectionKind.Hub)
        {
            // everything is checked before anything is stored: the sign-in client belongs to the same hub as the key, or the answer is not used
            if (wantSignIn && answer.SignIn is { } si && si.Issuer != answer.Base) return await Failed(ConnectOutcome.BadAnswer, "The answer of the other app is not valid.", "sign-in issuer is not the base");
            var current = await hubKeys.GetAsync(c.Ct);
            await hubKeys.SaveAsync(answer.Base, current.Url == answer.Base ? current.InnerUrl : null, answer.Key, c.Ct);
            if (wantSignIn && answer.SignIn is { } client1)
            {
                await hubSettings.SaveAsync(client1.Issuer, client1.ClientId, client1.ClientSecret, true, c.Ct);
                directory.Forget();
                issuer = client1.Issuer;
            }
            if (wantAi && answer.Ai is { } ai)
            {
                await hubKeys.SaveAiAsync(ai.Base, null, ai.Key, c.Ct);
                aiBase = ai.Base;
            }
            await store.SaveAsync(ask.Granter, ConnectionKind.Hub, name, answer.Base, null, answer.Scopes, answer.AppId, issuer, aiBase, c.UserId, c.Ct);
        }
        else await store.SaveAsync(ask.Granter, ConnectionKind.App, name, answer.Base, answer.Key, answer.Scopes, answer.AppId, null, null, c.UserId, c.Ct);

        await audit.AddAsync(who, "connect.link.done", ip, $"{ask.Kind} {ask.Granter} scopes={string.Join(",", answer.Scopes)}{(issuer is null ? "" : " signin")}{(aiBase is null ? "" : " ai")}", c.Ct);
        return new ConnectDone(name, ask.Kind, answer.Scopes, issuer is not null, aiBase is not null);
    }
}

/// <summary>
/// Unlinks from the granter: <c>DELETE {base}/api/connect/me</c> with the key as Bearer, so the granter takes the key back (and, at the hub, the sign-in client). Nothing is forgotten here: the key stays until <see cref="ForgetConnection"/> runs, so
/// a granter that cannot be reached leaves the person a choice (try again, or forget on purpose). A dangerous step (AUTH-15): it asks for the proof here, and <see cref="ForgetConnection"/> uses it up. Execute: it calls another server.
/// </summary>
public sealed class UnlinkConnection(AppConnectionStore store, ConnectClient client, HubKeyStore hubKeys, AuditStore audit) : Service<Guid, string>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings, Area.Admin) { StepUp = "connect.unlink" };

    protected override async ValueTask<Result<string>> Run(Call<Guid> c)
    {
        if (await store.FindAsync(c.In, c.Ct) is not { } row) return Error.NotFound("connect.unknown", "This connection is not there (anymore).");
        string? key = row.Kind == ConnectionKind.App ? await store.KeyOfAsync(row.Id, c.Ct) : await HubKeyOf(row, c.Ct);
        if (key is null) return "none";
        var told = await client.UnlinkAsync(row.BaseUrl, key, c.Ct);
        if (told.Ok) return told.Value ? "revoked" : "gone";
        await audit.AddAsync(c.Caller.Name, "connect.link.failed", c.Client.Address, $"{row.Origin} unlink {ConnectOutcome.Of(told.Error!)}", c.Ct);
        return told.Error!;
    }

    /// <summary>The hub's key, only while the hub's address is still the one this connect made (the person may have pointed it elsewhere by hand since).</summary>
    private async Task<string?> HubKeyOf(ConnectionRow row, CancellationToken ct)
    {
        var hub = await hubKeys.GetAsync(ct);
        return hub.Url == row.BaseUrl ? hub.Key : null;
    }
}

/// <summary>
/// Forgets the connection here: the key (for another app, the row; for the hub the key and its address) and, for the hub, the sign-in client and the AI connection, but only what THIS connect made and only while it is still as it made it
/// (an address the person changed by hand since stays). The history says what the granter was told (<see cref="ForgetInput.Remote"/>). A dangerous step (AUTH-15): the proof is used up here (<see cref="ServiceInfo.SpendsProof"/>).
/// </summary>
public sealed class ForgetConnection(AppConnectionStore store, HubKeyStore hubKeys, HubSettingsStore hubSettings, HubDirectory directory, AuditStore audit) : Service<ForgetInput, None>
{
    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings, Area.Admin) { StepUp = "connect.unlink", SpendsProof = true };

    protected override Error? Validate(ForgetInput input) => AskRules.RemoteWords.Contains(input.Remote, StringComparer.Ordinal) ? null : Error.Invalid("invalid", "This step is not valid.");

    protected override async ValueTask<Result<None>> Run(Call<ForgetInput> c)
    {
        if ((await c.Tx.QueryAsync(AppConnectionStore.ByIdSql, AppConnectionStore.Read, c.Ct, c.In.Id)).FirstOrDefault() is not { } row) return Error.NotFound("connect.unknown", "This connection is not there (anymore).");
        var removed = new List<string>();
        if (row.Kind == ConnectionKind.Hub)
        {
            if ((await hubKeys.GetAsync(c.Ct)).Url == row.BaseUrl) { await hubKeys.ClearAsync(c.Ct); removed.Add("key"); }
            if (row.SigninIssuer is not null && (await hubSettings.GetAsync(c.Ct)).Url == row.SigninIssuer) { await hubSettings.ClearAsync(c.Ct); directory.Forget(); removed.Add("signin"); }
            if (row.AiBase is not null && hubKeys.OwnFrom(await hubKeys.GetInstanceRowsAsync(c.Ct)).Url == row.AiBase) { await hubKeys.ClearAiAsync(c.Ct); removed.Add("ai"); }
        }
        await store.DeleteAsync(c.Tx, row.Id, c.Ct);
        await audit.AddAsync(c.Tx, c.Caller.Name, "connect.link.unlink", c.Client.Address, $"{row.Kind} {row.Origin} remote={c.In.Remote}{(removed.Count == 0 ? "" : " forgot=" + string.Join(",", removed))}", c.Ct);
        return new None();
    }
}
