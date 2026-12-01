using Base.Core;
using Base.Service;

namespace Base.Accounts;

// The granting half of connect (CONTRACT-03): the services behind the consent page (read the connected app of an origin, grant, deny) and behind the two doors that answer without a session (redeem a code, unlink by the app's key).
// The checks are in ConnectRules, the rows in ConnectStore; nothing here fetches anything from the asking app, and no key or code is ever written to the history.

/// <summary>The connected app of an origin, if there is one (for "already connected" and the changed return address on the consent page). One statement. The permission of the settings: only the one who may connect sees it.</summary>
public sealed class ReadConnectedApp : Service<string, ConnectedApp?>
{
    public override ServiceInfo Info => new(Op.Read, BasePermissions.Settings);

    protected override async ValueTask<Result<ConnectedApp?>> Run(Call<string> c) =>
        (await c.Sql.QueryAsync(ConnectStore.ByOriginSql, ConnectStore.Read, c.Ct, c.In)).FirstOrDefault();
}

/// <summary>
/// What the person allowed (Allow on the consent page): issues the one-time code. A dangerous step (AUTH-15): the person must have confirmed it is them in the last five minutes, and that proof is USED UP by this very call
/// (<see cref="ServiceInfo.SpendsProof"/>), so every grant asks again. The input is checked first, so a wrong request never asks for the proof, and a refusal after it (a changed return address without the tick) rolls the spending back. The key is not
/// made here but when the code is redeemed; the history names the person and the app, never a code. Write: the code row, the history entry and the proof go in one transaction.
/// </summary>
public sealed class GrantConnect(ConnectStore store, ConnectOptions options, AuditStore audit) : Service<ConnectGrantInput, ConnectGranted>
{
    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings) { StepUp = "connect.grant", SpendsProof = true };

    protected override Error? Validate(ConnectGrantInput input) =>
        DenyConnect.Check(options, input.Request) is { } bad ? bad
        : input.Scopes.Length == 0 || !input.Scopes.All(s => input.Request.Want.Contains(s, StringComparer.Ordinal)) ? Error.Invalid("connect.no_scope", "Tick at least one right the app asked for.")
        : ConnectRules.OriginOf(input.Iss) != input.Iss ? Error.Invalid("invalid", "The address of this app is not valid.") : null;

    protected override async ValueTask<Result<ConnectGranted>> Run(Call<ConnectGrantInput> c)
    {
        var req = c.In.Request;
        var existing = (await c.Tx.QueryAsync(ConnectStore.ByOriginSql, ConnectStore.Read, c.Ct, req.Origin)).FirstOrDefault();
        // an origin known with ANOTHER return address needs the person's tick (else a page of the same origin could send the keys to another path)
        if (existing is not null && existing.ReturnUri != req.Return && !c.In.ReplaceReturn)
            return Error.Conflict("return_changed", "This app was connected with another return address.");
        var code = ConnectRules.NewCode();
        await store.IssueCodeAsync(c.Tx, c.In, c.UserId, ConnectRules.Hash(code), c.Ct);
        await audit.AddAsync(c.Tx, c.Caller.Name, "connect.grant", c.Client.Address, $"{req.Name} ({req.Origin}) scopes={string.Join(",", c.In.Scopes)}{(existing is null ? "" : " again")}", c.Ct);
        return new ConnectGranted(code, existing is not null);
    }
}

/// <summary>Deny on the consent page: nothing is created, the history says the person refused. Write (one entry in a transaction of its own).</summary>
public sealed class DenyConnect(ConnectOptions options, AuditStore audit) : Service<ConnectRequest, None>
{
    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings);

    /// <summary>The request as the service must see it: it passes the same checks as at the page (a wrong request is not trusted because it came through a form).</summary>
    internal static Error? Check(ConnectOptions options, ConnectRequest r) =>
        ConnectRules.Check(r.GivenName, r.Return, string.Join(",", r.Want), r.State, r.Challenge, "S256", options.Scopes).Error is null ? null : Error.Invalid("invalid", "The request is not valid.");

    protected override Error? Validate(ConnectRequest input) => Check(options, input);

    protected override async ValueTask<Result<None>> Run(Call<ConnectRequest> c)
    {
        await audit.AddAsync(c.Tx, c.Caller.Name, "connect.deny", c.Client.Address, $"{c.In.Name} ({c.In.Origin})", c.Ct);
        return new None();
    }
}

/// <summary>
/// The exchange (<c>POST /api/connect/token</c>): the server of the asking app gives the code, the verifier and the return address, and gets the key once. No session: the code, its verifier and the return address are the proof. A wrong verifier or return
/// address uses the code up; a second presentation of a redeemed code fails and, with the right verifier and return address, takes back what the code made (RFC 6749 4.1.2). The history gets an entry for every exchange, replay and failed try of a real
/// code (never the code, the verifier or a key; a code nobody issued leaves none). Execute: the logic owns its transaction, and the doors count wrong tries per address before anything is compared.
/// </summary>
public sealed class RedeemConnect(ConnectStore store, AuditStore audit) : Service<ConnectRedeemInput, ConnectRedeemed>
{
    public override ServiceInfo Info => ServiceInfo.Public(Op.Execute);

    protected override Error? Validate(ConnectRedeemInput input)
    {
        var v = new Validator();
        if (string.IsNullOrEmpty(input.Code) || input.Code.Length > 200) v.Fail("code", Validator.NotValid);
        if (string.IsNullOrEmpty(input.Verifier) || input.Verifier.Length > 200) v.Fail("code_verifier", Validator.NotValid);
        if (input.Return is not { Length: > 0 and <= 300 } || ConnectRules.UriProblem(input.Return) is not null) v.Fail("return", Validator.NotValid);
        return v.Error;
    }

    protected override async ValueTask<Result<ConnectRedeemed>> Run(Call<ConnectRedeemInput> c)
    {
        var result = await store.RedeemAsync(ConnectRules.Hash(c.In.Code), c.In.Verifier, ConnectRules.Canonical(c.In.Return)!, c.Ct);
        const string who = "(connect)";
        switch (result.Outcome)
        {
            case ConnectRedeem.Ok:
                var app = result.Redeemed!.App;
                await audit.AddAsync(who, "connect.exchange", c.Client.Address, $"{app.Name} ({app.Origin}) scopes={string.Join(",", app.Scopes)}", CancellationToken.None);
                return result.Redeemed;
            case ConnectRedeem.Reused:
                await audit.AddAsync(who, "connect.reuse", c.Client.Address, result.Revoked is { } r ? $"{r.Name} ({r.Origin}) key revoked" : "key was already replaced", CancellationToken.None);
                break;
            default:
                if (result.Known) await audit.AddAsync(who, "connect.failed", c.Client.Address, result.Why, CancellationToken.None);
                break;
        }
        return Error.Invalid("invalid_grant", "The code is not valid (anymore).");
    }
}

/// <summary>The key of an app that unlinks itself (<c>DELETE /api/connect/me</c>): the key is revoked. No session: the key is the proof. A key that is not a live key of this app is <c>invalid_key</c>.</summary>
public sealed class UnlinkConnect(ConnectStore store, AuditStore audit) : Service<string, ConnectedApp>
{
    public override ServiceInfo Info => ServiceInfo.Public(Op.Execute);

    protected override Error? Validate(string input) => string.IsNullOrEmpty(input) || input.Length > 200 ? Error.Unauthorized("invalid_key", "The key is not valid.") : null;

    protected override async ValueTask<Result<ConnectedApp>> Run(Call<string> c)
    {
        var app = await store.RevokeByKeyAsync(c.In, c.Ct);
        if (app is null) return Error.Unauthorized("invalid_key", "The key is not valid.");
        await audit.AddAsync("(connect)", "connect.unlink", c.Client.Address, $"{app.Name} ({app.Origin})", CancellationToken.None);
        return app;
    }
}
