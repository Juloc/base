# Plan: the shared AI client and key store (hub track H2, contract stage 2)

Status: plan, 2026-11-29. Nothing built. Model: the AI client the calendar app built for itself. Questions to the JulOS chief are at the end.

## Goal

An app uses AI through the hub with one line, and without a hub it says "not available":

```csharp
var answer = await ai.AskAsync(ctx.Person(), "tasks.sort", system, text);   // Result<string>: the text, or a fixed error code
```

Nothing else in the app knows about keys, addresses, limits or the hub. CODE-01 holds: an app without a hub works, and every AI feature answers `ai_unavailable`.

## What the base brings

1. **The key store** (contract stage 2, "the encrypted key store"). The hub address and the **app key** are kept in the app's own database, encrypted with the `SecretBox` of the base. A key is never shown again, never logged, never in an environment variable. A settings card *Connections* (admin only, `ui/hub.js`) holds the hub address and the app key, pasted by hand (the manual way of stage 2). The same store later takes the keys of the adoption by pairing code, and the hub key (hub to app).
2. **The client** `HubAi` in `Base.Web` (`AddBase` registers it). Its call order, taken from calendar:
   1. Is the AI switched on for this person, and is a hub set up? If not, `ai_off`.
   2. Count the call **before** it is made, against the person's daily limit and a daily cap for everybody, in one locked statement. If a limit is reached, `ai_limit`, and nothing goes to the hub.
   3. `POST {hub}/api/ai/v1/chat` with `Authorization: Bearer <app key>`, a timeout (60 s), and the answer read with a size cap (200 KB).
   4. Map the hub's codes to ours: `ai_used_up` (the budget is used up, with `resetsAt`), `ai_unavailable` (hub away, 5xx, provider off), `ai_failed` (no usable answer).
   It logs only the purpose and the code, never a text or a key.
3. **Limits as settings** (OPS-03):
   - `ai.enabled`, per person: on or off.
   - `ai.daily_calls`, per person, 1–100, default 20.
   - `ai.daily_calls_cap`, for the installation, default 60.
   The table `ai_usage` is a migration of the base. Days are counted in the person's time zone, so a person who has none set is counted in UTC.
4. **Texts**: `err.ai_off`, `err.ai_unavailable`, `err.ai_limit`, `err.ai_used_up` and `err.ai_failed` in German and English.
5. **What stays in the app**: its prompts, the context it builds, and parsing the answer. The rules for that are a separate topic for later (the owner: allow-lists only, the boundary in the code).

## After it: notify with an outbox (H5)

Same key store and client. `await notify.SendAsync(person, title, text, link)` posts to `POST /api/apps/notify`. When the hub is away, it waits in an outbox (100 messages, 24 hours, as the contract says). It needs the scope `notify` on the app key.

## Order

1. Agree the questions below with the JulOS chief.
2. Build in base as 0.5.0 (minor: a new part, nothing breaks), with tests against a test hub like `TestHub`.
3. calendar switches from its own client to the base's at its next sync, the first app to do so. Then todo, finance and school-notes.

## Questions to the JulOS chief

1. Is `POST /api/ai/v1/chat` with `{ model, effort, maxTokens, stream, messages }` and the answer `{ text }` the shape to build on? Is that also true for errors, `{ error: { code, resetsAt } }`?
2. Is the app key from *Apps, key for an app* the same key that later carries the scopes `notify` and `bindings`? Or is the AI key a key of its own today?
3. Should the base send `X-Hub-Token` (the person's sign-in token) so the hub can count per person? Or does the app count alone?
4. Does the hub offer a model choice the admin may pass on (the owner wants admins to offer levels)? If so, what are the names?
5. When will `POST /api/apps/notify` and the adoption by pairing code (`POST /api/hub/link`) exist, so the base builds the matching half?
