# Working on the base

```bash
tools/check.sh
```

is the one check before a push: the build, the tests and the walkthrough of the start app (every page at 375, 820 and 1440 px, light and dark; an app of server pages, 1.0, also without script, with the server time and the counts of every page against their budgets, and one table at the end). In the base repository it walks the 0.x start app and the 1.0 one, each with its own line. Its last line is `check: green` or `check: red (...)`.

```bash
scripts/test.sh
```

runs the tests (it starts a throwaway PostgreSQL in Docker and removes it again; with `BASE_TEST_DB` set it uses that database).

```bash
scripts/outdated.sh
```

lists what is out of date (packages within the .NET line the base holds, the actions of the workflows, the images); it runs before every release.

To look at the start app, `tools/check.sh` walks it (pictures included), or make an app with `scripts/new-app.sh notes ../notes --head` and start it with Docker Compose as its README says; the start app has no Dockerfile of its own (the template's is `templates/app/Dockerfile`).

- The parts: [CLAUDE.md](../CLAUDE.md) has the map of the code and the working rules.
- Decisions with their reasons: [DECISIONS.md](DECISIONS.md). Third-party code: [THIRD-PARTY.md](../THIRD-PARTY.md).
- The contract between an app and the hub (draft; stage 1 is built): [CONTRACT.md](CONTRACT.md). The first trial against a real hub: [HUB-TRIAL.md](HUB-TRIAL.md). The agreed design is `docs/BASE.md` in the JulOS repository.

## The README pictures

`templates/app/screenshots.sh` (in an app `dev/screenshots.sh`) makes the pictures of the README from nothing with the walkthrough's pictures mode
(`tools/walkthrough.sh --pictures`): a throwaway instance, a test account, the made-up rows of `walkthrough-seed.sql`, every named page at 375 px
and 1440 px, light and dark, in English (DOC-04, DOC-05). The base's own four pictures in `docs/screenshots/` come from the start app:

```bash
SHOTS_OUT=/tmp/base-pictures SHOTS_PAGES="start=/ settings=/settings catalog=/base/catalog" templates/app/screenshots.sh
```

Then copy the four the README names (`start-wide-light`, `start-phone-light`, `settings-phone-dark`, `catalog-wide-dark`, and `desk-wide-light` from `/base/catalog/desk`) into `docs/screenshots/`
and look at them: made-up data only (SEC-06).
