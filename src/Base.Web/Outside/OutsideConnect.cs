using Base.Accounts;
using Base.Core;
using Base.Service;

namespace Base.Web;

/// <summary>Where the connect door sends the person: the provider's authorization address, and the state the flow cookie carries (the same value, which only the browser that began it holds).</summary>
public sealed record OutsideBegun(string AuthorizeUrl, string State);

/// <summary>
/// The logic of connecting an outside account (decision 367), the one place the doors and the services share: the start of a flow (here), the finish under the person's own session and the disconnect. An app whose own service must do more at the same moment (keep
/// its own rows, read the lists of the account) calls these and wraps them in its own service; the services of the base are thin wrappers over the same methods.
/// </summary>
public sealed class OutsideConnect(OutsideStore store, OutsideClient client)
{
    /// <summary>
    /// Starts a flow for the signed-in person: a random state (only its hash is stored), a PKCE verifier (S256; sealed), the hash of the person's session (only that session may finish it) and the address the person goes to. The redirect address is this app's own
    /// callback at <paramref name="origin"/>, which must be https or this machine (the provider sends a code there). Fails with <c>outside.no_client</c> while no client is stored.
    /// </summary>
    public async Task<Result<OutsideBegun>> BeginAsync(Caller caller, OutsideProvider provider, string origin, CancellationToken ct)
    {
        if (ConnectRules.OriginOf(origin) is not { } own || ConnectRules.IssProblem(own) is not null) return Error.Invalid("outside.insecure", "Connecting an outside account needs this app to be reached over https.");
        var cl = await store.GetClientAsync(provider.Name, ct);
        if (cl is null) return Error.Invalid("outside.no_client", "This provider is not set up for this installation.");
        var state = ConnectRules.NewState();
        var verifier = ConnectRules.NewVerifier();
        var redirect = own + provider.CallbackPath;
        await store.SaveFlowAsync(provider.Name, OutsideRules.StateHash(state), caller.UserId, OutsideRules.SessionHash(caller.SessionId), verifier, redirect, ct);
        return new OutsideBegun(client.AuthorizeUrl(provider, cl.ClientId, redirect, state, verifier), state);
    }
}
