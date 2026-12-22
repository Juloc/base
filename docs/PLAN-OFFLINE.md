# Plan: the offline set (a list that opens, ticks and takes new lines without a network)

Kind (a), list with actions, is built. Kind (b) read-only copy and (c) files have a name in `OfflineKind` and no code.

## Registration (C#)

```csharp
Offline = [ new OfflineSet("shopping", "/shopping", "shopping.title", typeof(ReadShopping))
{
    Actions = [new("tick", typeof(TickShopping)), new("add", typeof(AddShopping))],
    Days = 7, MaxRows = 500, RowBytes = 2048, Fields = [],          // may only be smaller
    View = v => new OfflineList(v),                                 // the default; an app's own component for its own display
} ]
```

- Read service: `Service<None, IReadOnlyList<OfflineRow>>`, Read. Action service: `Service<OfflineInput<T>, OfflineAnswer>`, Write.
- Start stops for: more than 3 sets; a kind other than list; a bad name or page; larger limits; a service that is not User/Admin, not Read/Write as above, has a step-up, is dangerous or critical, has `Restore` or `NoUndo` (deletes), says `GoesOut` (goes outside), is `Secret` or `Transient` (sensitive), or is named Delete/Purge/Trash/Erase/Remove/Clear/Drop/Empty/Discard. Area Admin is refused, read or action.
- The page: `LoadAsync`, `PostAsync` (without script) of `OfflineSets`; the markup is `View` with rows, the shell is the same `View` without rows.

## Two JSON addresses per set (`/api/offline/<set>`, listed in `RawDoors`)

Both need the session cookie and `X-Base: 1`; the device's random id travels in `X-Base-Device`.

- `GET`: `{person, token, lang, days, rows:[{id,text,sub,group,done,version,mark,dueFrom,fields}]}`.
- `POST` (own Origin AND the session's form token): `{token, person, actions:[{id,name,at,row,version,mark,input}]}` (at most 100) answered with `{answers:[{id,state,why}]}`; `state` is `done`, `already` or `dropped`. Each action runs alone through `RequestScope.Run` (permission, input check, transaction, AUTH-12) in the order sent. A person may send 300 actions a minute, refused and repeated ones too (`RateLimit`, in memory); past it `429` with `Retry-After`, or `200` with the answers of what still ran, and the device sends the rest later. The body is at most 512 KB, which holds 100 actions of any size.
- `410 {"error":"offline.gone","scope":"set"|"all"}`: the person may not read the set any more (403/404 of the read service), or is blocked or deleted (known from the device id). `401`: no session (the device keeps what waits). `409 offline.other_person`. `403 request.refused`: no or wrong token.

## The action envelope (what the app's service gets)

`OfflineInput<T>(OfflineCall Call, T Input)`; `Call` = `Id`, `At`, `TimeReplaced` (older than 7 days or more than 2 minutes ahead: then the arrival), `Row`, `Mark`, `VersionMatches`, `RowVersion` (now, null when the row is gone). `Input` is at most 1 KB.

- `VersionMatches`: the row's version is the one the action was made on, or this device's own earlier action changed it from that version (so tick then un-tick offline both count).
- The app answers `OfflineAnswer.Done`, `Already` or `Dropped(code)`; base never drops on its own for a version. `OfflineTick.Decide(isTicked, wanted, versionMatches)` is the ready rule: a newer change stays, a late un-tick is dropped.
- The row an add makes takes the action's `Id` as its id, so it can be ticked before it was ever sent.

## Server memory (migration Base.Web 012)

- `offline_actions(user_id, id, set_name, device, row_id, declared, resulting, state, code, received)`: claimed inside the write's own transaction, so a number runs once; a repeat gets the first answer. Kept 30 days.
- `offline_devices(device, user_id, seen)`: who last read on a device, so a blocked or deleted person can be told "gone". Kept 60 days.

## The device (`c/offline-core.js`, IndexedDB `base-offline`, no token in it)

- `meta` (person, device id, language, send lock), `copies` (one per set: rows, fetched at), `queue` (number, set, name, input, row, version, mark, at, label, tried, sent), `notes` (what was dropped).
- At most 500 actions wait; then `queue` adds nothing and leaves one note. It adds nothing either when the store belongs to another person by then (checked in the same transaction, as `wipe` does before it deletes).
- `readCopy(set)`, `queue(set, action)`, `takeBack(id)` (only while never put on the wire). Sending: on open, return, network back, and every 30 s while something waits; one tab at a time (Web Locks, else a lease in `meta`). An answered action leaves the queue together with the next fresh copy.
- Text is written with `textContent` and attributes only.
- `b-offline` (frame of every page of an app with sets) sends, checks the person, asks before a sign-out with waiting actions; `b-offlinelist` draws the ready list.

## Worker: only for the declared address

Navigation to exactly the page (no query): the network; after 3 s or without a network the shell, only when a copy that has not expired is on the device, else as before. A late answer is dropped (the shell's script fetches the rows itself and lays the waiting actions over them). The shell is a static file under `/a/<build id>/shell/`, one per language, without a person, a token or a row. Every other page is as before; an app without sets gets the worker of before.

## Every way a copy is deleted

| Cause | What goes |
|---|---|
| Sign-out (waiting actions are sent first, else a short question) | everything (script, and `Clear-Site-Data`) |
| Another person's page, or the server names another person | everything |
| `410` scope `set` (access to this list ended, permission gone) | that set's copy, queue, notes |
| `410` scope `all` (blocked, deleted) | everything |
| Copy older than the set's days (7) | the rows |
| A waiting action older than 28 days (the server forgets numbers after 30) | that action, named in the quiet line |
| The browser's own cleaning (storage pressure, iOS) | whatever it likes; base promises nothing there |

A session that only ran out keeps copy and queue for the same person.
