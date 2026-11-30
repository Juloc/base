# Working on {{TITLE}}

One container plus PostgreSQL, built on the shared base (version {{BASE_VERSION}}, a copy in `base/`).

- Rules: [CLAUDE.md](../CLAUDE.md) and [base/RULES.md](../base/RULES.md).
- The app's own code is in `src/{{NS}}/`; `base/` is a copy of the base and is not edited here.
- The parts of the interface with their code: `http://localhost:8080/base/catalog.html`.
- Run without Docker: a PostgreSQL, then `BASE_DB="Host=...;Database=...;Username=...;Password=..." dotnet run --project src/{{NS}}`.
- Before every push: `base/tools/check.sh` (the build, the file rules, the tests, the walkthrough; `--quick` leaves the walkthrough out). Its last line is `check: green` or `check: red (...)`.
- The walkthrough alone: `base/tools/walkthrough.sh`. It starts a throwaway instance, opens every place of the menu at 375, 820 and 1440 px, and puts pictures and `summary.md` into `~/.local/share/base-walkthrough/` (the last 3 runs). It needs Docker and a Chromium on the machine. Rows for it are in `scripts/walkthrough-seed.sql`, deeper pages in `scripts/walkthrough-pages.txt`.
- The README is the product page (DOC-01 to DOC-04): when the app changes what it does or how it looks, the README and its screenshots in `docs/screenshots/` change with it. `dev/screenshots.sh` makes them from nothing with the base's walkthrough (a throwaway instance, the made-up rows of `scripts/walkthrough-seed.sql`, every page of its `PAGES` at 375 px and 1440 px, light and dark); write the app's pages into `PAGES` and look at the pictures before they go in.
- Tests (TEST-01): when the app gets a test project, move `tests/TestDbGuard.cs` into it and ask for the database through it. A missing test database skips the database tests on a developer's machine and fails them in CI (`CI=true`), so a workflow can never pass by skipping them.
