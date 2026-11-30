# base: working rules

The shared base of the app family: every new app is made from this repository. Short list; if a rule does not help, delete it.

0. **The owner's ground rules apply on top** (the agent rules, loaded from `~/.claude/CLAUDE.md` on the owner's machine).
1. **The rulebook is [docs/RULES.md](docs/RULES.md).** Rules have numbers (`AUTH-03`); cite them in comments and reviews. A change that touches a rule changes the rule, its test and the code in one commit.
2. **The base knows every part** (CODE-07, the owner's rule of 2026-11-29). An app builds a missing part itself as a stopgap so it is never held up, tells this chat at once and hands the part over; the base builds it properly (catalogue entry, tests) for its next release. Parts of the look are always taken over; a server part when a second app needs it. Later steps (passkeys, notify, pairing) are not built ahead.
3. **Own code, few packages** (CODE-02, CODE-03): Npgsql, Argon2 and Microsoft's token library, nothing else without changing the rule. Never write cryptography, password hashing, WebAuthn or TLS.
4. **No build step in the browser** (CODE-06), **plain SQL with numbered migrations** (DATA-01, DATA-02), **settings in the app** (OPS-03), **a Compose file without variables** (OPS-02).
5. **Nothing private in the repository or its history** (SEC-06): no domain names, real addresses, host names, keys, tokens, passwords or personal paths; examples use `192.0.2.x` and `example.com`. Look at `git diff` before every push.
6. **Never type a real password.** Test accounts use throwaway values on localhost only.
7. **Test sparingly, verify by running** (TEST-01 to TEST-04): before every push `tools/check.sh` (the build, the tests, the walkthrough of the start app; last line `check: green`), then look at its pictures or the running start app (375 px and wide, light and dark). Say what was not checked. A test that is red without a cause in the code is taken out the same day and gets a fix of its own.
8. **Everything an app relies on is a promise.** Changing a file under `src/` or `ui/` changes every app at its next sync: bump `VERSION`, write the `CHANGELOG.md` entry, mark what breaks. Before a release run `scripts/outdated.sh` (OPS-07): versions are looked up live, never taken from memory.
9. **Docs change with behaviour**, in the same commit. Small decisions go into [docs/DECISIONS.md](docs/DECISIONS.md), one sentence with its reason.
10. **Commits** are small with a clear subject, never force. Work goes to `dev` without asking (agent rules C-04): build branches are merged there, dev releases are pre-release tags. One change is one result, small and short-lived; while the build of `dev` or `main` is red nothing else is merged, the fix goes first (TEST-03). A release is `dev` merged into `main` with the tag and GitHub Release, only with the owner's yes; a change that alters every app's look is shown to him first. Build chats run on Sonnet, this chat on Opus (C-20).

## Map

| Where | What |
|---|---|
| `src/Base.Core` | `Result`, `Error`, `Validator`, `Ids`, `PageRequest`/`Page`/`Cursor`, `ManualTime`, `Memory` (give memory back after a burst). No dependency. |
| `src/Base.Data` | `Db` (SQL helpers, transactions), `Migrator` and `MigrationSet`, `Database` (data source, wait and migrate). |
| `src/Base.Accounts` | `AccountService` (setup, sign-in, account), `PeopleService` (invitations, roles, block, delete), `HubAccounts` (the person and the session after a sign-in through the hub), `AppRoles`, `UserStore`, `SessionStore`, `InviteStore`, `AuditStore`, `PasswordHasher`, `Totp`, `RecoveryCodes`, `SecretBox`, `LoginLimiter`, `SetupCode`; `Migrations/`. |
| `src/Base.Web` | `BaseApp` (the four calls of an app: `AddBase`, `StartBaseAsync`, `UseBase`, `MapBase`), `SecurityHeaders`, `Auth/` (guard, `RequireRole`, cookie, endpoints, `StepUp` and `.RequireStepUp()`: confirm it is you, AUTH-15), `People/` (admin endpoints, invitation steps), `Hub/` (sign-in through the hub: flow, tokens, directory, settings; `HubKeyStore` and `HubAi`, the AI through the hub, AI-01), `About.cs` and `HealthState` (the contract), `Settings/` (rules, store, endpoints), `ProxyTrust`, `UiFiles` (serves `ui/` under `/base/`), `Pwa` (manifest, icons and service worker from `BaseAppOptions`). |
| `ui/` | The look, no build: `tokens.css`, `base.css`, `base.js` (also `colorPicker`, `accentColor`, `brand`, `saveFile`, dialogs that block), `icons.js` (two packs, `BRANDS`), `parts.js` (table, tabs, chips, number box, chart, live feed, timeline, ring, folding card, flash, tick button, text steps, side panel, period stepper, category picker), `i18n.js` + `i18n/`, `auth.js` (setup, sign-in, invitation), `gate.js` (the door's card: `authCard`, `stateCard`), `account.js` (settings cards, `aiCard()`, `confirmIdentity()`, `withStepUp()`), `people.js` and `hub.js` (admin cards, `connectionsCard()`), `qr.js`, `catalog.html` (the living catalogue). |
| `samples/StartApp` | The start project: a small real app (a list with detail, form, settings, people, central sign-in), its Dockerfile and Compose file. `new-app.sh` copies it. |
| `samples/Skeleton` | The walking skeleton of 1.0: one page, one service, a stub session. Temporary; it becomes the start app in step 4. |
| `scripts/` | `measure.sh` (the skeleton's table of times and counts, and the statements the database logged), `new-app.sh` (make an app), `sync-base.sh` (renew an app's copy), `check-app.sh` (drift and file rules), `test.sh` (tests with a throwaway PostgreSQL), `outdated.sh` (what is out of date, OPS-07). |
| `tools/` | What an app runs on itself, copied into its `base/tools/`: `check.sh` (the one check before a push, TEST-03), `walkthrough.sh` and `walkthrough.cs` (pictures and measurements of every page, TEST-04; drives Chromium with .NET alone). |
| `templates/` | `CLAUDE.app.md` (the rule file of every app) and `app/` (the other files `new-app.sh` writes: README, docs, Dependabot, `screenshots.sh`, `tests/TestDbGuard.cs`). |
| `tests/Base.Tests` | Security and logic tests; `HubSignInTests` (with `TestHub`, a small hub that signs with a test key), `HubAiTests` (with `TestAiHub`, a small AI gateway) and `PeopleTests`; `RuleFileTests`, `ContrastTests`, `RulebookTests` check rules from the files. |
| `docs/` | `RULES.md`, `DECISIONS.md`, `LESSONS.md` (what went wrong before, DOC-06), `SIGN-IN-WITH-HUB.md`; `CONTRACT.md` is the draft of the contract with the hub (stage 1 is built, of stage 2 the key store and the AI), `AI-CLIENT.md` the plan of the AI client, `HUB-TRIAL.md` the first trial against a real hub. |

How an app uses the base: [docs/GUIDE.md](docs/GUIDE.md) (the README is the product page, DOC-01). The agreed design: `docs/BASE.md` in the JulOS repository.
