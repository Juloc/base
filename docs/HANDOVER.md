# Handover of the base chief (2026-12-05, on the Windows PC)

The exact state when work stopped for the move. Delete this file once the next chat has taken it over.

## The way of working (the owner, 2026-12-04 about 20:00, through the JulOS chief)

Full speed on `dev` with every feature, no mockup rounds, no small releases. UI is built from the kit and the family's style; the owner looks at it live and asks for changes then. ONE release at the end, 2.0.0, with his yes. Apps build on base `dev` locally (all app chiefs were told: no 1.5.0).

## Branches

| Branch | State |
|---|---|
| `origin/dev` 9e0b755 | outside accounts (decision 367), the connect key fix (369) |
| `dev-next` (this branch) | `dev` plus three merges, NOT yet checked: `kit-owner-points` (368: flat page, icon rule KIT-03, split button, sheet foot), `install-link` (370: `install.json` at first start, AUTH-09 first central admin; reviewed, its own check green), `kit-bugs` (371 and 368 point 6: the password eye on fields added later, Escape on dialog pages, the sheet foot that never covers the last field; its own check never ran). Next step: ONE full `tools/check.sh` here; when green, fast-forward `dev` to it and push. |
| `kit-owner-points`, `install-link`, `kit-bugs` | merged into `dev-next` |
| `settings-part` 185166a | stopped for the move. Built: the save bar only while changed, the leave question "Änderungen speichern?" with a local `next` path, the settings side menu with "Zurück zur App" first and the shorter person menu, the PC tokens and CSS, `SplitView`, arrow keys in rows and menus, catalogue entries, walkthrough behaviours, unit tests, decisions 372-374, SHELL-03 to SHELL-05, GUIDE, CHANGELOG. Only steps 1-3 were ever compiled; step 4 (the PC layout, last commit "WIP") never was. No test, walkthrough or check ran (the load stayed above 8). Next: build, unit tests (SettingsFormTests, ShellTests, PeoplePageTests, SplitViewTests, CatalogueTests, RulebookTests, RuleFileTests), the walkthrough, a look at 375 and 1440 px light and dark, then one full check and a merge into `dev`. Not done: `SplitView` on the People pages. Built from `dev-next` e77d77c. |
| ui-designer `claude/base-16-mockup` | stopped mockup work (WIP); no longer needed under the new way, kept only so nothing is lost |

## Next, in order

1. The full check of `dev-next`, then `dev` = `dev-next`, push.
2. Finish `settings-part`, one check, merge into `dev`.
3. Caddy's points: the bulk-action pill (desktop at the table's foot, phone inside the navigation pill, replacing "Auswählen"), the external link (URL and IP underlined, the new-tab icon inside the link).
4. The date and time field in the page's language (a text field formatted per language, the kit's calendar popup with script), Calendar's DayRail (short blocks keep their title) and WeekGrid (an all-day row, titles on the phone).
5. The outside accounts' screens (the connect card, the administrator's client form).
6. K3: the eight JulOS shell parts (icon grid with page dots, dock row, search pill, swipe-up drawer with A-Z, full-bleed view, floating toolbar pill, star rating, a stronger "not checked" mark).
7. Notify: web push (a port of JulOS's `WebPush.cs`, .NET primitives only), the person's choice "through JulOS / from this app", events, an outbox, workers.
8. The file store (upload into the data folder, quota, served safely), sharing a row, a public door without an account.
9. Security items: `hub_sub` bound to the hub's issuer, history by user id, the AUTH-12 check for Execute tools; the sample's Undo restores the old value; the pool size; the walkthrough flakes (sign-in layout shift under load).
10. An end-to-end try of the install link against a real JulOS dev instance (the JulOS chief plans it).

## Waiting for the owner (in the JulOS chief's big question round)

Pictures (recommended: no package for 1.0), passkeys (none in base), mail (none), backup (by JulOS), browsers (Chromium plus a look on his iPhone), device pairing (not for 1.0), a shared PostgreSQL (allow both shapes). Build on these recommendations where a part does not depend on the answer.

## Rules that stay

Builders on Sonnet (high effort for sign-in, keys and databases), at most two by day, one at night; one full check per slice; heavy jobs only at a 1-minute load under 8, `nice -n 10`, at most two on the machine; nothing private in the repository; commits as the GitHub noreply address; never force.

## Since the move (2026-12-05)

- The Windows fixes are on `dev-next`: `.gitattributes` (LF everywhere, copied into new apps), the MANIFEST check without CR and in one `sha256sum -c`, the disk test, Chrome or Edge for the walkthrough. Docker in Git Bash may need a clean `DOCKER_CONFIG` (Caddy's finding, not fixed yet).
- `ai-changes` (decisions 375-378, TOOL-06) is merged with `dev-next` and checked once for both; then `dev`.
- GitHub is not reachable from this PC (router DNS, the owner decides): commit locally, push later.
- The owner answered B1-B7 as recommended (through the JulOS chief); their decision lines are still to be written once the JulOS chief names them.

## App requests since the move, in the order above

- Todo: outside accounts: a "remove client" service; a client change revokes the old grants.
- Todo: HubNotify (connect `want=notify`, `POST /api/apps/notify` at the hub, at most 50 a call, to a hub sub or a role), the person's choice per app, an outbox.
- School Notes: the file answer (binary, owner check, nosniff, strict CSP) with the file store; a `BeforeDeletePerson` veto inside the delete's transaction (also on a `/confirm` replay) that revokes device tokens; the hand-back to an app scheme after sign-in with an allow-list in `BaseAppOptions` (exact scheme and host; high effort); `HubAi.AskAsync` with model, effort and timeout per call (capped). Stays on net10.
- The owner: AI without JulOS: the asking half takes the `ai: {base, key}` extra from any granter that granted `ai`; the connections page offers "connect to an AI app"; JulOS stays the default; one AI link at a time.
- The AI app: `ConnectOptions.ExtraForAsync` (ValueTask, ct; the old form stays) and a hook `ConnectOptions.OnChanged(tx, app, scopesBefore, scopesAfter)` inside revoke, unlink and a narrowed grant. No AI budget in the contract.
- Calendar: `Card.Id`; a small `LinkButton`; the date field in the page's language, DayRail short blocks, WeekGrid's all-day row and titles under 600 px.
- The owner (22:10): the swap of the person menu and the settings side menu is for the DESKTOP only; `settings-part` restores the phone's old menu before its merge.
- Caddy: the bulk-action pill and the external link (see Next, point 3).
