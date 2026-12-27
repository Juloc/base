# {{TITLE}}: start here

{{TITLE}} is an app of the family (say here in one sentence what it is for). base version: **{{BASE_VERSION}}** (the copy in `base/`, never edited here).

Read first: [base/START.md](base/START.md) and [docs/STATE.md](docs/STATE.md). The owner's agent rules apply on top.

## Special here

- The app's colour is `--accent-hue: {{ACCENT}}` in `src/{{NS}}/Assets/app.css`, equal to `AccentHue` in `{{NS}}Host.cs`.
- Before a push: `base/tools/check.sh`; last line `check: green`.
- The README is the product page (DOC-01), no work notes.

## Where things are

| Where | What |
|---|---|
| `src/{{NS}}/{{NS}}Host.cs` | what the app is (`BaseAppOptions`) |
| `src/{{NS}}/Pages/`, `Components/` | pages and the app's own parts |
| `src/{{NS}}/Service/`, `Logic/`, `Data/` | operations, writes, records |
| `src/{{NS}}/Migrations/` | numbered SQL scripts |
| `src/{{NS}}/Texts/` | `de.txt`, `en.txt` |
| `tests/{{NS}}.Tests/` | tests, page budgets among them |
| `scripts/` | made-up rows and pages of the walkthrough |
| `base/` | the copy of the framework |
| `Dockerfile`, `docker-compose.yml` | one container plus PostgreSQL |

## Look up when needed

- How something is written: `grep -n '<word>' base/GUIDE-CONTENTS.md`, then those lines of `base/GUIDE.md`.
- A rule: `base/RULES-INDEX.md`, then `grep -n 'AUTH-03 ' base/RULES.md`.
- Mishaps: `base/LESSONS.md` and `docs/LESSONS.md` (write yours there).
- Why: `docs/DECISIONS.md`.
