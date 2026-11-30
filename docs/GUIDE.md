# How an app uses the base

What a developer of an app needs beyond the README: the parts that come without writing a file, the interfaces for devices and other apps,
and the AI. The rules are in [RULES.md](RULES.md); the parts of the interface with their code are at `/base/catalog.html` of every running app.

## Make an app

```bash
scripts/new-app.sh notes ../notes --accent 152
```

That writes a complete repository: the app's own project (`src/Notes/`, a copy of the start project under its new name), a copy of the base (`base/`),
Dockerfile, Compose file, the agent rules (`CLAUDE.md`) and a README. Then, in the new folder:

```bash
docker compose up -d --build
```

```bash
docker compose logs app
```

Open `http://localhost:8080`, enter the setup code from the log, create the first account. The app runs. Now replace the example feature
(a list of things to remember: list, detail, form, settings) by what the app is for, and keep the pattern. The parts of the interface
with their code are at `/base/catalog.html` of every running app.

`--accent` is the colour of the app as an angle on the colour wheel (0 to 359), or `--color '#00e5ff'` a colour itself (written as `--accent-color` and `AccentColor`); `--title "..."` the name people see. Then write what the app is for in `Description` of `Program.cs`: the sign-in card, `/api/about` and the manifest show it.

## Keep an app up to date

```bash
scripts/check-app.sh ../notes
```

shows whether the app's copy of the base was edited there, how far it is behind the newest release of the base (loudly from three missed releases on), and a few rules it can check from the files.

```bash
scripts/sync-base.sh ../notes
```

renews the copy from the newest stable release (a tag `vX.Y.Z`) of the app's own major version (the first number of `base/VERSION`), never from what is still being built on `main`, and never into a higher major by accident: when one exists, sync and `check-app.sh` say so in one line, and `sync-base.sh <app> --major` is the deliberate move to it. `--pre` also takes pre-release tags (`v1.0.0-dev.1`), inside the app's major unless `--major` is given too. Read [CHANGELOG.md](../CHANGELOG.md) first; then build and look at the app. `new-app.sh` makes an app from the newest stable release of the highest major (`--pre`: pre-releases too). To try something not yet released in an app, all three take `--head`: the working tree as it is; sync again after the release.

## Check an app before a push

```bash
base/tools/check.sh
```

run inside an app, is the one check before every push: the build, the file rules above, the app's tests and a walkthrough in a browser. Every step answers in one line, the last line is `check: green` or `check: red (...)`. The walkthrough (`base/tools/walkthrough.sh`, also on its own) starts a throwaway instance of the app, opens every place of the menu at 375, 820 and 1440 px, and reports a page wider than its window, a table that scrolls the page, layout that jumps while loading, console errors and failed requests; its pictures go to `~/.local/share/base-walkthrough/`. It needs Docker and a Chromium on the machine, and is skipped with a note where they are missing.

## Installable: manifest, icons, offline

An app is a PWA without writing a file: the base serves `/manifest.webmanifest`, the icons and `/sw.js`, all made from the one `BaseAppOptions` of `Program.cs`.

- **Manifest:** name, short name (the name, or its first word when it is longer than 12 characters), the description (German when given), start path, `standalone`, the page colour of the app as theme and splash colour (from the accent).
- **Icons:** `/icon.svg` and `/icon-maskable.svg` draw the app's `Icon` (a name from `ui/icons.js`) on its accent colour; PNGs for 192, 512, maskable 512 and the `apple-touch-icon` (180) are drawn by the base itself from the same shapes (no image library). The colour is `AccentColor = "#rrggbb"` when the app names a colour (the same as `--accent-color`, `check-app.sh` compares), else its `AccentHue`.
- **Offline shell:** `/sw.js` keeps only the static shell (SEC-08): the page, `app.css`, `app.js`, `/base/`, `/i18n/`, the manifest and the icons; an app with more static files adds them with `ShellPaths = ["/fonts/", "/logo.png"]` (a folder ends with a slash). Never a page or an answer that needs a session. The cache is named after the app, its version and the version of the base, and old caches go when the new worker takes over.
- **In the page:** `index.html` names the manifest, the icon and `<link rel="apple-touch-icon" href="/apple-touch-icon.png">`; `app.js` calls `pwa()` once. It registers the worker, shows a quiet "Offline" line when there is no connection (the shell still loads, data says so in words) and "Neue Version · Neu laden" when a new worker waits.
- **An app's own file wins:** a `manifest.webmanifest`, `icon.svg`, PNG or `sw.js` in its `wwwroot` is served instead of the base's (the base maps no endpoint for it), so an app with its own artwork keeps it; for the installed app it brings the PNGs too, since the base cannot draw them from an SVG. An old `sw.js` that calls `skipWaiting()` keeps working, but gets no "new version" offer.
- Not checked by a browser in the base's tests: installing itself (it needs a real device or Chrome's tools); `PwaTests` check what is served, the icons' pixels and the worker's text.

## A token interface next to the session

An app that serves a device or another app (a bearer key, no cookie, no `Origin`, paths with ids such as `/api/v1/assets/{id}`) declares a door in `BaseAppOptions.Doors`: `new ApiDoor("/api/v1", ctx => CheckKey(ctx), maxBodyBytes: 1 << 20)`. The check is required. Under a door the base asks for no `X-Base` header, never reads the session cookie and sets no identity; it only limits the body and answers 401 when the check says no. Everything else of `UseBase` stays. The base's own paths cannot be a door (SEC-07).

An endpoint that takes a large body under a path with an id (an upload) declares it where it is mapped: `app.MapPut("/api/sites/{id}/files/{**path}", Upload).WithMaxBody(50 << 20)`. It counts only behind a session (SEC-04); `LargeBodyPaths` stays for exact paths.

An app that already owns a table called `schema_migrations` sets `MigrationTable` to another name (DATA-04).

## The AI through the hub

An app asks the AI of the hub in one line and gets the text or a fixed code (AI-01): `await ai.AskAsync(ctx.Person(), "tasks.sort", system, text)` (`HubAi`, registered by `AddBase`). The administrator pastes the hub's address and the app key on the card `connectionsCard()`; each person switches the AI on with `aiCard()`. Without a hub every AI feature says "not available" and everything else works. The prompts and reading the answer stay in the app. The plan and the hub's answers: [docs/AI-CLIENT.md](AI-CLIENT.md).
