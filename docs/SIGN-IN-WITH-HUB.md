# Sign in through the hub

An app on the base can let people sign in with the central sign-in of the family (the hub, JulOS) **in addition to** its own form. The app keeps its own sessions and its own form; if the hub is down, the form still works (CODE-01). The rules are AUTH-13 and AUTH-14 of [RULES.md](RULES.md); the hub's side is `docs/SIGN-IN.md` in the JulOS repository.

## What happens

1. The person taps "Sign in with *name of the hub*" on the sign-in page. The page asks the app (`POST /api/auth/hub/begin`), which makes a random `state`, `nonce` and PKCE verifier, stores them for ten minutes, sets a cookie that ties the flow to this browser, and answers with the address of the hub's authorize endpoint.
2. The hub signs the person in (its own password and second factor) and sends the browser back to `/api/auth/hub/callback?code=...&state=...`.
3. The app takes the flow (once), checks that the cookie and the state belong together, exchanges the code (client secret and PKCE verifier) and checks the ID token: signature from the hub's published keys (ES256 only), issuer, audience (this app's client id), lifetime, `nonce`, and that `sub` and `sid` are there.
4. It finds the person by `sub` (a new person is made the first time, named after the claim, unless it can be joined to an account first, see below) and reads the role from the claim `role`. A role this app does not list means **no access**: nobody is made, no session is given. Otherwise the app makes **its own session**, exactly as after a password, and writes the `sub` and the `sid` on it. Of the hub's tokens only the ID token is kept, on that session, as the sign-out hint.
5. **Sign out everywhere:** when the person's session at the hub ends (for whatever reason) the hub posts a signed logout token to `/api/auth/hub/backchannel-logout`; the app ends the sessions that carry that `sid`. **Access over:** when the person may no longer use the app, the hub puts the claim `access_ended` = `true` (a JSON boolean, always with `sub`) into that token. The app then ends everything of the person (sessions, keys, keys of apps they connected, links) and lets no key or password of the account count until a new sign-in through the hub with a role; what ended stays ended. The last active administrator keeps their own sign-in. Without the claim, or with `false`, only the sessions end. When the person signs out in the app, the app goes on to the hub's `end-session` with the ID token as `id_token_hint` (kept on the session for this, gone with it) and its own address as `post_logout_redirect_uri`: the hub session ends, the other apps hear of it, and the person is back in the app.

A person of the hub is **never joined to a local account by name or mail**: a hub person called like a local one becomes a second person with a numbered name. They have no password here. Their role is read again at every sign-in and cannot be changed in the app's list of people (the list shows where the person comes from). They can be blocked or deleted here; a blocked person gets no session from the hub. A new one reaches the app's `IRegistrationHook` (`JoinKind.Hub`, same transaction: a refusal makes nobody), a role the hub changes reaches `IPersonChanged`.

## Joining a person of the hub to an account that exists

An account of the app can be **joined** to a person of the hub (`users.hub_linked`). It then keeps its password, its second factor, its passkeys, its **role** and its place in the list (which says "Signs in with *hub*"); the hub's role only decides whether the person may come in (a role this app does not list: no access), it never raises or lowers the role, and the name is not taken over. A blocked account stays blocked, and a blocked account is not joined. The last-administrator protection (AUTH-12) is unchanged. A hub sign-out (back channel) ends the sessions made through the hub, never one of a password or a passkey. A blocked account that was never joined does not stop its owner from getting a new account through the hub when nothing proves the old one: to keep somebody out, block them at the hub as well.

A joined account counts only at **the hub it was joined at**: after the app is connected to another address, the old hub id signs nobody into that account (`hub.taken`), also when the new hub uses the same id. The person signs in with their password, disconnects and connects again. People the hub made are matched by the id as before. An app's own statements on `users.hub_sub` do not check this. Before the address of the same hub is changed, joined people should have a password or passkey of their own, as the join counts only at the old address.

A session the hub made sets up no passkey, as it changes no password or authenticator. A password change does not end the connection (the password page says so); **Disconnect** does. The account page names the hub person it is connected to.

A join needs **both**:

1. **a proof of the account in this browser**: the base's own session, or, for a host that brings older accounts along, `IHubJoinProof` (below); never a name, a mail address or a parameter of the address;
2. **a sign-in at the hub finished in this very flow** (state, flow cookie, nonce as always).

Between the two waits a **pending row** (`hub_joins`): the value of a `SameSite=Strict` cookie (256 random bits, only its hash stored), ten minutes, used once, bound to the person the question names. The callback cannot see the app's cookies (the request comes from the hub), so an unknown `sub` moves on by a page of the app's own to `GET /api/auth/hub/continue`, which looks for the proof. Nobody is made while an account could be joined and before that look.

What the person sees (`/sign-in/join`):

- **A proof names an account with no hub id:** one question, "Connect your *hub* account "*name*" with your account "*account*"?", with **Connect** and **Another account** (which signs the account out and asks for another with the app's own sign-in; the question comes again after it). One press joins and signs in, in one transaction (the hub id free, the account active and not joined, the row used up).
- **No proof, an app with `BaseAppOptions.HubAsksFirst`:** "Do you already have an account here?" with **I have an account** (the app's sign-in form, then the question) and **Start new** (the person is made). In a frame of the hub's desk "I have an account" opens a window of the app, where an older session is there; the window takes a single-use code with the post (never anything in an address), asks, and hands the session back to the frame as after a sign-in (decision 759).
- **No proof, no `HubAsksFirst`:** the person is made, as before.

A waiting row ends with the hub's sign-out and with a sign-out of the app. While a row waits, the sign-in page starts nothing by itself (no silent hub, no outside provider), so it never loops.

### From the settings

The account page of an account of the app says whether it is connected. **Connect** (while the hub is on) asks, then starts the flow of the hub for this account only (`hub_flows.join_user`): after the hub the same question names both accounts. Only the session that asked can answer it, and a hub account that already belongs to another person here is refused (`hub.taken`; an administrator deletes the unused one first). **Disconnect** works only while the account keeps a way in (a password that signs in, with the second factor where the app asks one, or a passkey on an app that has an address for them) and ends the sessions made through the hub. A session made by the hub changes no password or authenticator of a joined account: sign in with the password for that. In a frame of the hub's desk "Connect" opens in a tab of its own.

The history of the account says `hub.linked`, `hub.unlinked` and `hub.refused` with the reason.

### A host that brings older accounts along

```csharp
public sealed class MyProof : Base.Web.IHubJoinProof
{
    // the person of the base that the HOST'S OWN session, checked now (there, not run out, not revoked, account enabled), belongs to; else null
    public ValueTask<Guid?> PersonAsync(HttpContext context, CancellationToken ct) => ...;
}
services.AddSingleton<IHubJoinProof, MyProof>();   // and BaseAppOptions.HubAsksFirst = true while old accounts are not all joined
```

The answer is the whole proof: check the session completely and never answer from anything the browser merely says. It writes nothing and may be asked several times for one flow. A session of the base wins over it. It may name an imported person whose second factor is not set up yet: after the join they sign in through the hub; an import that runs out then only drops the old hash.

## What to enter in the hub

Per app, in the hub (settings, security, the sign-in centre, only the owner):

| Field | Value |
|---|---|
| Name | what people see |
| Return address | `https://<address of the app>/api/auth/hub/callback` (exactly; the app shows it in its settings card) |
| Address after sign-out | `https://<address of the app>/` (exactly; the settings card shows it). The app sends it with the hint of the person's ID token, so the hub signs out without asking and the person lands back in the app. Without it the hub asks first and the person stays at the hub |
| Back-channel logout address | `https://<address of the app>/api/auth/hub/backchannel-logout` (the settings card shows it); the hub posts only to `https` (`http` only while its own address is `http://localhost`-like), and refuses addresses of the local network unless the app is ticked as "on the local network" |
| Roles | the keys of the roles of the app: the list is in the settings card and in `/api/about` (`admin`, `member`, ...) |

The hub then shows the **client id** and a **secret once**. A role the app does not know gives no access, so give every person a role from this list.

## What to enter in the app

Settings, **Central sign-in** (only the role `admin`):

- **Address of the hub**: `https://` and no path (`http://localhost:...` only for development on one machine). The secret travels to this address, so nothing else is accepted.
- **Client id** and **secret** from the hub. The secret is stored encrypted with the key of the app (`data/secret.key`), sent only to the hub, and never shown again; leave the field empty to keep it.
- **Check connection** reads the description of the hub (`/.well-known/openid-configuration`, its keys) and the hub's name for the button: first `julos_display_name` from that description, then an anonymous `/api/about`; without either the button carries the name of the host. It also shows an error in words.
- **On/off**: only when address, client id and secret are all there. Off: no button, no flow; a logout from the hub still ends sessions.

Everything takes effect at once, without a restart. Nothing of this is in an environment variable or the Compose file (OPS-02, OPS-03).

## Try it on one machine (containers)

Browser, app and hub must all use the same address for each of them (the hub's address is the issuer in every token; the app's address is compared exactly). `localhost` is wrong inside a container. Use names under
`.localhost` (both sides accept them as "this machine"), put them as **network aliases** on one shared Docker network, and let each service listen on the **same port inside as outside**:
`http://julos.localhost:18390` and `http://startapp.localhost:18391`. In the hub, tick "App on the local network" for the app (its alias resolves to the Docker network).

## Things to know

- **Time:** the check allows a minute of difference between the clocks; a token is five minutes old at most.
- **A key change at the hub:** the app reads the hub's keys again when it meets an unknown key (at most once a minute).
- **The hub's address from the app's machine:** the app calls the hub itself (description, keys, token). It must be able to reach the address that is entered. Links to link-local addresses are refused.
- **The app's own address:** the return address is built from the address the browser used. Behind a reverse proxy set the trusted proxies (settings, installation), otherwise the app builds `http://` or an inner host name and the hub refuses the return address.
- **If the hub is away:** the button asks the hub when it is pressed and says so in words; the own form works. "Check connection" does not test the secret (the hub asks for it only when somebody signs in): a wrong secret shows as "failed" at the first sign-in, the log has `The hub refused the code (401)`.
- **Name on the button:** read from `julos_display_name` in the hub's sign-in description (JulOS publishes it without a session), else from an anonymous `/api/about` (1.1.0).
- **Sign-out at the hub without a hint:** the hub asks first (a form). JulOS 0.26.0 fails that form in Chromium (`Origin: null`, see the trial); with the hint the base now sends, it is not needed.
- **Health:** when the app cannot reach the hub during a sign-in, `/api/health` says `degraded` until the next success. Nothing else changes.
- **Silent sign-in** (decisions 758, 759): a visit of the sign-in page asks the hub with `prompt=none` and shows the page without an error when nobody is signed in there.
- **Not done:** refresh tokens, the hub's `amr` (how the person signed in there).

## Checked and not checked

The tests (`tests/Base.Tests/HubSignInTests.cs`) run the whole flow against a small hub in the test project that signs with a test key: success, wrong `state`, missing flow cookie, repeated callback, wrong `nonce`, issuer, audience, expired, wrong key, `none`, HS256, unknown role, unreachable hub, logout token (valid, wrong signature, wrong audience, expired, repeated, ID token instead of logout token). A sign-in against a real JulOS 0.26.0 on one machine was done by hand on 2026-11-24 (every case of the list a to l); it is not automated. Not tried: a key rotation at the hub with a running app, real https behind a proxy, browsers other than Chromium.

## Inside a window of the hub (0.4.4)

Every app may be shown inside a window of the hub: `Embeddable` in `BaseAppOptions` is on by default (since 2.0.1-dev.34; an app that must never be framed sets it to `false`). While a hub is connected and switched on, the app then names that hub's origin as the one allowed frame ancestor and says `"embed": { "hub": true }` in `/api/about`; the hub offers its window only for such apps. `about.connect` (`{ back, roles, scopes }`) tells the hub how the app wants to be connected: the return path, the sign-in roles and the rights it may ask, the same as its own connect page sends, so a store that connects the app asks exactly that. It works when hub and app are the same site (https, subdomains of one domain): the session cookie stays `SameSite=Strict`.

## Confirm it is you: gone (decision 762, AUTH-15)

The hub is never asked again for a step. Since 2.0.1-dev.27 there is no `POST /api/auth/hub/confirm`, no `prompt=login`, no `max_age=0` and no `auth_time` check: a critical step of a person of the hub asks "Really?" on the same page like that of any other person, and runs at once on the press (see the guide, "A critical step asks Really"). The sign-in at the hub (begin, callback, silent start) is unchanged.

## In the 1.0 host (step 6b)

An app on the pages of 1.0 (`AddBase`) uses the same flow and the same code; what the hub knows does not change: the return address, the address after sign-out and the back-channel logout address are the ones above (`/api/auth/hub/callback`, `/`, `/api/auth/hub/backchannel-logout`). What changed is how the person's browser meets it, because there is no script:

- **The button** on the sign-in page is a form that posts to `/api/auth/hub/begin` (with the next stop, `next`, a path of the app) and gets a small page that moves on to the hub by itself (not a 303: see decision 239), or a 303 back to `/sign-in?hub_error=<code>` with the words of what went wrong. It stands there only while a hub is switched on and nobody is signed in. The own form is always there.
- **The callback** signs in, sets the session cookie and answers with a tiny page that moves on by itself (to `next`, else `/`), not with a redirect: the session cookie is `SameSite=Strict`, and a browser withholds such a cookie from a request that follows a visit from another site (a redirect does), but not from one that a page of the app starts. A failure of a sign-in is a plain redirect to `/sign-in?hub_error=<code>`.
- **Sign-out** of a person of the hub goes on to the hub's `end-session` with the hint, as before (through the same kind of page).
- **The continue door** `GET /api/auth/hub/continue` (when a question comes first) is one more of these endpoints; its proof is the cookie of the pending row.
- **Which of these endpoints exist** is one list, `RawDoors` in `Base.Web`, with the proof each one answers with (the own origin, the session and its form token, the state of the flow, a signed token); a test fails for an endpoint under `/api` that is not on it.

## Several accounts at the hub (decision 1156)

A hub with `SeveralAccounts` may switch the person on a browser. For an app nothing is new: it gets the back-channel logout for the session that left (with `sid` and `sub`), ends it, and the next silent sign-in (decision 758) is the other person. A late or repeated logout token names the old `sid` and ends no newer session. The hub keeps an app closed on that browser until it took the token. A session the app made with its own password or passkey is not the hub's and gets no logout: the desk's `desk_as` ends it when the app is opened from the desk (only from the same site; typed addresses are not covered). What the app keeps in the browser is cleared by the app's own pages when another person arrives. A hub that sends its own logout tokens should know what it counts as delivered (decision 1156); a base app answers 200 also for a session it does not have.

## Set at the hub, valid in the app (decision 1138)

A hub may say about a person: **language** (the standard claim `locale`), **time zone** (`zoneinfo`), and light or dark, colour and density (one claim of the family, `base_ui`: `{"scheme": "dark", "accent": "#00897b", "density": "compact"}`). A claim that is not there means "not set at the hub". The app takes only these five, checks each with the rule of the setting, keeps them apart from the person's own settings (`hub_settings`, by the hub's address and `sub`) and removes them with the link to the hub.

- **At sign-in** the claims of the ID token replace what was stored for the person.
- **When something changes** the hub posts to the back-channel logout address a form with `settings_token` (not `logout_token`): a JWT signed with the hub's key, header `typ` `settings+jwt`, claims `iss`, `aud` (the app's client id), `sub`, `iat`, `exp`, `jti`, `events: {"urn:base:event:settings": {}}` and the values above (all of them; what is missing is cleared). No `nonce`. It is checked like the logout token (signature, issuer, audience, lifetime, `iat` at most five minutes old, `jti` once); neither token is taken for the other. A `sub` the app does not know is answered 200 and changes nothing.

