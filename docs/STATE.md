# State of base (2026-12-07, evening)

The hand-over page for the next chat. `dev` = 2.0.0-dev.22 (merge 044f229), every slice below merged, full tests green (1545), CI `new-app` fixed (7d630c3). Never checked here: the walkthrough (`tools/check.sh` needs Docker), real phones, Safari and Firefox.

## Done in 2.0 (decisions 388 to 408)

- Passkeys (AUTH-17, 388). The desktop shell, all 13 slices (389 to 402): workspace and app grid, desk settings, frame, dock, launcher, context menu, frame policy, windows per device, folders by drag, switcher with live recents, search with sources, notifications (SHELL-05), widgets (SHELL-04).
- Phone push in every app (403, the CODE-03 exception: JulOS's Web Push ported with the RFC vectors).
- The hub message client (CONTRACT-04, 404); connect extras, `OnGranted` and the install grant (405); `hubInner` in install.json (406).
- For other threads: TOOL-03 mode `chat` (394), AI person id from the hub subject (393), StateTag (KIT-05, 397), the Docker socket mark in OPS-02 (396), registration modes and `IRegistrationHook` (AUTH-11, 401), raw doors of an app, GoOn to `*.localhost`, `Facts`, `Place.Check` (400).
- The file part F1 and F2 (FILE-01 to FILE-05, 407 and 408): storage, quota, attachments, share links with step-up, the public door `/f/<token>`.

## Next, in this order (the owner's choices)

1. **F3, thumbnails** with NetVips (the owner allowed the package on 7 Dec: change CODE-02 and C-13, keep libvips up to date, decode in a limited way: size caps, timeouts). The seam is `IFileObserver`.
2. **Done (dec. 410): phone notifications as joined cards** like the mockup (`ui-designer` dev, `designer/src/live/julos-shell/launcher-notifications.html`); today the sheet is the grouped list.
3. **Page templates, ALL of them** (the owner's card, 7 Dec): list, detail, form, settings, overview with numbers and tiles, wizard (steps), timeline/calendar view, files view. No plan yet: plan, mockups (do not wait for an OK), build.

## How to work here

Build through Sonnet subagents, Opus reviews (sign-in, keys and money closely, the rest by samples). Tests: PostgreSQL 16 at `/usr/lib/postgresql/16/bin`, `BASE_TEST_DB` on a throwaway cluster. Pictures: two per page (PC light 1440, phone dark 375). After `dev` changes, run `scripts/test-new-app.sh` too (the CI job `new-app`).
