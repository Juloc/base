# base

base is the shared foundation of a family of small self-hosted web apps: one command makes a new app that already signs people in safely, looks finished on a phone and on a wide screen, and runs as one container.

![The start app's list on a wide screen, light](docs/screenshots/start-wide-light.png)

## What it does

- **A new app runs in minutes:** one command writes a complete repository with a small working example, its tests, a Dockerfile and a Compose file; `docker compose up -d` starts it.
- **Pages that answer at once and work without script:** every page is made on the server and arrives finished, so a slow phone or a blocked script never leaves a page half there; a little script only adds comfort.
- **Signing in is safe from the first start:** a password with an authenticator app, recovery codes, a list of devices, and no default password; people are invited by a link that works once.
- **Every app looks and works the same:** one menu, one set of controls and icons, light and dark, German and English; whoever knows one app finds their way in all of them.
- **Phone first:** every part is made for 375 px and grows on a wide screen; the page never scrolls sideways.
- **Each person makes it theirs:** a colour, light or dark, a language and a time zone, and every date and time on every page is shown in that zone.
- **Optional sign-in and AI through a hub:** an app can let people sign in through a central hub and ask its AI, and works fully without it.
- **An AI can work in an app for you, safely:** a model reads and changes things as you, through one door every app has; nothing is changed until you allow that tool or approve the exact values, dangerous tools always ask, and a page lists every call with a button to undo it.
- **A look you can take anywhere:** the whole look is one small kit of plain CSS, its icons and its own font, with a page that shows every part; one colour of your choice gives every other colour, in light and dark.
- **Updates stay small:** a script renews an app's copy of the base from the newest release and shows what it changes.

| Phone, light | Phone, dark |
|---|---|
| ![The start app's list on a phone, light](docs/screenshots/start-phone-light.png) | ![The start app's settings on a phone, dark](docs/screenshots/settings-phone-dark.png) |

![The catalogue of the parts on a wide screen, dark](docs/screenshots/catalog-wide-dark.png)

## Install

You need git, Docker and the .NET SDK of `global.json`. From a copy of this repository:

```bash
scripts/new-app.sh notes ../notes --accent 152
```

```bash
cd ../notes && docker compose up -d --build
```

```bash
docker compose logs app
```

Open `http://localhost:8080`, enter the setup code from the log and create the first account. The app runs; replace the example (a list of things to remember) by what the app is for. The parts of the interface with their code are at `/base/catalog` of every running app.

**Update:** `scripts/check-app.sh ../notes` shows how far an app is behind; `scripts/sync-base.sh ../notes` renews its copy of the base from the newest release. Read the changelog first, then build and look at the app.

**Backup:** the base keeps nothing of its own. An app keeps everything in its two volumes (`data` and `db`); back those up as its README says.

## More

- [docs/GUIDE.md](docs/GUIDE.md): how an app uses the base (options of `new-app.sh`, how a page, a service and a text are written, installing as an app, interfaces for devices, the AI).
- [docs/RULES.md](docs/RULES.md): the rulebook with its numbered rules; [docs/DECISIONS.md](docs/DECISIONS.md), [docs/LESSONS.md](docs/LESSONS.md).
- [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md): working on the base itself (tests, versions, the pictures).
- [docs/SIGN-IN-WITH-HUB.md](docs/SIGN-IN-WITH-HUB.md), [docs/CONTRACT.md](docs/CONTRACT.md), [docs/AI-CLIENT.md](docs/AI-CLIENT.md): the hub.
- [docs/IDEAS.md](docs/IDEAS.md): what is not here yet. [CHANGELOG.md](CHANGELOG.md), [THIRD-PARTY.md](THIRD-PARTY.md).

Licence: [MIT](LICENSE).
