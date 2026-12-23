# Flow tests

A flow drives a running app the way a person does and says at which step it stopped working. A flow writes data: run it
only against a throwaway instance, never against an installation with real data.

## The file

One step per line, `# ` starts a comment. The five examples in `samples/StartApp/flows/` are create-item, edit-item, delete-undo (delete and Undo), search-filter (search and "Only open") and settings-save (a setting saved and set back).

| Step | What it does |
|---|---|
| `open /items/new` | opens that path of the app |
| `fill Title = Milk` | the field with this label or accessible name; `yes` or `no` for a tick box; the text or value of an entry for a list; `2026-12-31` for a date |
| `press Save` | clicks the button or link with this name (real mouse); `press More \| Menu` takes the first of the names that is there (a name differs between a phone and a wide screen); a `*` in a name stands for any text (`press * Open`: the tile "12 Open") |
| `press key Enter` | presses Enter in the field the last `fill` used (a search field asks); no other key yet |
| `expect text Entry added.` | the visible text of the page holds this (case does not matter; the text of a read-only field counts) |
| `expect no text Milk` | the visible text of the page does not hold this (waits up to 10 seconds for it to go) |
| `expect url /items/*` | the path is this; `*` stands for one segment; with `?` the query counts too |
| `expect once Milk` | the visible text holds this exactly once |
| `expect button Tick off: Milk` | there is a button or link of this name (nothing is pressed) |
| `network off` / `network on` / `network slow` | the app is cut off (and the browser says it is offline), comes back, or answers only after many seconds; the flow then goes through a relay of the runner |
| `tab 2` / `tab 1` / `close tab` | another tab of the same browser (made when new) / the tab is closed and an empty one takes its place |
| `device 2` / `device 1` | a browser context of its own: other cookies and storage |
| `forget cookies` | the session is gone without a sign-out |
| `expect kept nothing` / `no token` / `text Milk` / `no text Milk` | what the offline lists keep on the device (IndexedDB `base-offline`); `no token` looks for the form token of the page |
| `expect shell` / `expect no shell` | the page is (not) the shell of an offline list |
| `queue 500 quick` | puts that many add actions into the set's queue on the device, with the function a page uses (`queue` of `c/offline-core.js`); the page must be one of the set |

Names are the whole label or button text, as the person's language shows them (the test account is English unless the
app decides otherwise); classes and ids play no part. When the page has several, the one in an open dialog wins, else the first.
Every step waits up to 10 seconds for what it needs; a button that lies under something else is a failure.

`${run}` (six letters, a dash and the width, such as `kqzmwa-1440`) is different on every run and width (put it into what a flow creates, so an earlier run cannot satisfy it).
`${NAME}` is the environment variable `FLOW_NAME`. When the runner made the test account itself (with no second factor),
`${user}` and `${password}` are there too. Passwords never go into a flow file.

On a desk that shows the app's own places as windows (`DeskOptions.OwnPlaces`, decision 503; the start app with `--desk-demo`) an `open /x` leads to the desk and the page is in a frame: the steps then work in the front window's page, and `expect url` reads that frame's address. A frame of another origin cannot be read; there the desk page itself stays the one the steps see.

A tick box or radio button that submits when it changes (a single choice of the category picker) takes the page away under the step: a gone element counts as done and the next step waits for the new page.

A field or list the app draws itself (not a native `input`, `textarea` or `select`) cannot be filled.

`tools/offline-flow.sh` runs the flows of `samples/StartApp/flows-offline` (the device side of the offline sets, decision 908) against the start app with `--offline-demo`. `FLOW_SEED` names a file of rows the runner adds after the account is made.

## Running

```bash
tools/walkthrough.sh --flows samples/StartApp/flows/*.flow
```

starts the app of this repository on a throwaway database, makes the test account, loads the walkthrough's seed rows, runs
the flows and removes everything again (Docker and Chromium needed). In an app: `base/tools/walkthrough.sh --flows ...`.

Without `WALK_PROJECT` the script takes the project in `src/` that uses Base.Web and is a program (`Sdk.Web` or `OutputType` Exe), never a library such as `App.Core`; of several, the one named like the repository (the name of its origin, then of its folder, without case), else the one with the shortest name (the order of folder names, and so the locale, plays no part).

```bash
tools/flows.sh http://127.0.0.1:8080 first.flow second.flow
```

runs them against an instance that already runs. With `FLOW_SETUP_CODE` set and the instance new, the runner makes the
test account first (localhost only); otherwise the flows sign in themselves.

Each file runs at 375 px and at 1440 px, one after the other in one browser, so the sign-in stays from flow to flow.
A failed step ends that run of the flow; the others go on. Exit code 0: all passed. 1: a step failed (a screenshot and one
line in `failures.txt` under `~/.local/share/base-flows/<time>/`, or under `FLOW_OUT`). 2 or 3: the flows could not run.

At night (`.github/workflows/nightly.yml`) an app with an executable `dev/demo.sh` walks with `dev/demo.sh --walk` (not at all, and red, while its demo.sh has no `--walk`), and its `flows/*.flow` run with `dev/demo.sh --flows` (an app that must not touch real things, such as docker-app with its made-up Docker), else with `base/tools/walkthrough.sh --flows`.
