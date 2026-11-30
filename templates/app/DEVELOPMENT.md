# Working on {{TITLE}}

One container plus PostgreSQL, built on the shared base (version {{BASE_VERSION}}, a copy in `base/`).

- Rules: [CLAUDE.md](../CLAUDE.md) and [base/RULES.md](../base/RULES.md).
- The app's own code is in `src/{{NS}}/`; `base/` is a copy of the base and is not edited here.
- The parts of the interface with their code: `http://localhost:8080/base/catalog.html`.
- Run without Docker: a PostgreSQL, then `BASE_DB="Host=...;Database=...;Username=...;Password=..." dotnet run --project src/{{NS}}`.
- The README is the product page (DOC-01 to DOC-04): when the app changes what it does or how it looks, the README and its screenshots in `docs/screenshots/` change with it. `dev/screenshots.sh` makes them from nothing (a throwaway stack, made-up data, every page at 375 px and wide, light and dark); write the app's pages into its `PAGES` and its made-up data into `seed()`.
- Tests (TEST-01): when the app gets a test project, move `tests/TestDbGuard.cs` into it and ask for the database through it. A missing test database skips the database tests on a developer's machine and fails them in CI (`CI=true`), so a workflow can never pass by skipping them.
