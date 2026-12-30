# base: start here

The shared framework of the app family: C# modules, the look, scripts; an app gets a copy in `base/`. Read [docs/START.md](docs/START.md) first, then [docs/STATE.md](docs/STATE.md). The owner's agent rules apply on top.

## A change gets in

1. A branch from `dev`; small commits, docs in the same commit, `CHANGELOG.md` line.
2. Tests of what changed, then merge into `dev`; never force. The full run goes beside it on GitHub (`tools/check-gh.sh`) and nobody waits for it, except for what touches data, sign-in or rights. A red `dev` is fixed first.
3. A tag (dev pre-release) only on a green full run: every app stands on it. Apps are lifted by `scripts/lift-apps.sh`. A release into `main` needs the owner's yes.

## Special here

- Everything an app relies on is a promise: bump `VERSION`, mark what breaks. Before a release `scripts/outdated.sh`.
- MUST rules of [docs/RULES.md](docs/RULES.md) are security: rule, test and code change in one commit.
- The CSS budget is full; a CSS override needs an entry (`tests/Base.Tests/css-overrides.txt`, KIT-07).
- Generated files (`RULES-INDEX.md`, `GUIDE-CONTENTS.md`, `PARTS-INDEX.md` and others) are made by `tools/gen-gh.sh` or `scripts/rules-index.sh`, never edited.
- Packages: only Npgsql, Argon2, Microsoft's token library, Fido2, NSec/libsodium, Microsoft.Bcl.Cryptography, NetVips, and in `Base.Ocr` RapidOcrNet, OnnxRuntime, SkiaSharp, PdfPig, PDFtoImage. No new one without the owner's yes; never own cryptography.
- A shared part an app needs is built here, never copied into the app.
- Nothing private in the repository or history (SEC-06): examples use `example.com`, `192.0.2.x`. Never type a real password.

## Where things are

- Code: [docs/MAP.md](docs/MAP.md). How it is written: [docs/GUIDE.md](docs/GUIDE.md) (find the lines in [docs/GUIDE-CONTENTS.md](docs/GUIDE-CONTENTS.md)).
- Rules by number: [docs/RULES-INDEX.md](docs/RULES-INDEX.md), then `grep -n 'AUTH-03 ' docs/RULES.md`.
- Why: `grep` in [docs/DECISIONS.md](docs/DECISIONS.md). Mishaps: [docs/LESSONS.md](docs/LESSONS.md).
