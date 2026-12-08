# State of base (2026-12-08)

The hand-over page for the next chat. `dev` = 2.0.0-dev.30 (a confirmation is one button, decision 418; a device is remembered for 30 days, decision 419; before them the sign-in in two steps, decision 417), every slice below merged, full tests green (1576), `scripts/test-new-app.sh` green. Never checked here: the walkthrough (`tools/check.sh` needs Docker), real phones, Safari and Firefox.

## Done in 2.0 (decisions 388 to 415)

- Passkeys (AUTH-17, 388). The desktop shell, all 13 slices (389 to 402): workspace and app grid, desk settings, frame, dock, launcher, context menu, frame policy, windows per device, folders by drag, switcher with live recents, search with sources, notifications (SHELL-05), widgets (SHELL-04).
- Phone push in every app (403, the CODE-03 exception: JulOS's Web Push ported with the RFC vectors).
- The hub message client (CONTRACT-04, 404); connect extras, `OnGranted` and the install grant (405); `hubInner` in install.json (406).
- For other threads: TOOL-03 mode `chat` (394), AI person id from the hub subject (393), StateTag (KIT-05, 397), the Docker socket mark in OPS-02 (396), registration modes and `IRegistrationHook` (AUTH-11, 401), raw doors of an app, GoOn to `*.localhost`, `Facts`, `Place.Check` (400).
- The file part F1 and F2 (FILE-01 to FILE-05, 407 and 408): storage, quota, attachments, share links with step-up, the public door `/f/<token>`.
- Rules and guide by lookup: `docs/RULES-INDEX.md`, `docs/GUIDE-CONTENTS.md` (409).
- F3 done (FILE-06, 410): thumbnails with NetVips, off the request, limited loaders; C-13 of the owner's rules still names the package list (not in this repository).
- Phone notices as joined cards (SHELL-05, 411), like the mockup (it shows joined cards, not fold-out stacks).
- 8 Dec: real icons of other apps on a desk (414, `DeskOptions.AppIcons`, `/desk/icons/<id>.png`), `DeskPaths.Search` public; fixes (415): passkey autofill without a field, catalogue widgets at 375 px, check-app.sh with a 2.0.0-dev copy (no v2 tag needed).
- Page templates, all eight (412, 413): list, detail, form, settings were there; new: overview `/overview`, import assistant `/items/import`, month grid `MonthGrid` + `/timeline` (items got a `due` day), files view (list/grid, sort, thumbnails). Table in GUIDE "Page templates".

## Paused (8 Dec, the owner said stop)

On branch `claude/project-thread-c0qj45`, NOT on `dev`: two-step sign-in (417), one-button confirm (418), remember device 30 days (419), vendored libraries + style nonce (420); `dev` has up to 416. The owner: base 2.0 is NOT done. Side menu, overall design and layout, tables and admin settings are unusable for him; earlier feedback was not applied. Next: collect his design feedback, ask him by cards what goes in, mockups PC (dense) and phone, build only after his OK; then Caddy as the first app.

## Next, in this order (the owner's choices)

1. Nothing open from the 7 December list. Known small points: a fresh picture shows an empty tile until its thumbnail exists; old files get no thumbnail; MonthGrid not in `Kit/demo.html`; week starts Monday (no setting). Ask the owner what comes next (KI-Freigaben in JulOS may bring base wishes).


## How to work here

Build through Sonnet subagents, Opus reviews (sign-in, keys and money closely, the rest by samples). Tests: PostgreSQL 16 at `/usr/lib/postgresql/16/bin`, `BASE_TEST_DB` on a throwaway cluster. Pictures: two per page (PC light 1440, phone dark 375). After `dev` changes, run `scripts/test-new-app.sh` too (the CI job `new-app`).
