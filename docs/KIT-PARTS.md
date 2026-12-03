# Kit parts: what exists, what is built, what is next

The inventory of the parts apps asked for (CODE-07: an app builds a missing part as a stopgap and the base takes it over). Three sources: the stopgaps of docker-app (`KitParts.cs`), the list of the UI designer (`MISSING-PARTS.md` of the ui-designer repository) and the list of the owner's chief chat. Each part is marked **exists** (with its component), **K1** (slice kit-parts-1, built in 1.4, in the catalogue) or **K2** (the next slice: the big interactive parts).

Rules of a part: markup from server C#, written for a page that works without script (PAGE-01); the look is in `Kit/kit.css`, no style attribute (SEC-02); every public component has a living example in the catalogue (KIT-02) and `Kit/demo.html` follows it.

## Stopgaps of docker-app (swap one to one, see the CHANGELOG for the names)

| Part | State | Component |
|---|---|---|
| list of rows, row with a round tile (tone), name, second line, extra, tags, whole row as a link, danger tint | K1 | `RowList`, `ListRow` (`ListRow.Of` takes the stopgap's arguments), `Lead` |
| values box with lines | K1 | `ValuesBox`, `ValueLine` |
| result box | K1 | `ResultBox` |
| hero card with number trio | K1 | `HeroCard`, `NumberTrio`, `TrioItem` |
| title of a block (`.ct`) and the quiet line (`.quiet`) | K1 | `BlockTitle`, `QuietLine` |
| filter chips with counts | K1 | `FilterChips`, `CountChip` |
| "Started 3 days ago" / "Stopped" | K1 | `StartedText` |
| time of day, date and time, count with its noun | K1 | `ClockText`, `Moment`, `Counted` |
| small bars | K1 | `Bars` |
| `Sequence` (children one after another, for a live region) | stays in the app | it is plumbing of the app's live region, not a part of the look |

## The owner's list

| Part | State | Component |
|---|---|---|
| list row, add row, delete row | K1 | `ListRow`, `AddRow`, `DeleteRow` (the markup the catalogue already showed, now parts) |
| page title | K1 | `PageTitle` |
| title row with an avatar | K1 | `TitleRow` with `Avatar` |
| back link | K1 | `BackLink` (`PageHead` keeps its own icon-only back for the phone) |
| big header with a tile | K1 | `BigHeader` |
| two fields side by side | K1 | `FieldPair` |
| full-width button | exists | `Button.Wide`, `LinkButton.Wide` (shown in the field example) |
| meter with a threshold mark | K1 | `Meter.Mark` (`Meter.MarkPercent` is the clamped position) |
| field error state | exists | `FormControl` with a failed `FormState` ("A field in error") |
| password reveal | K1 | `FormControl.Reveal()`: a plain button, turned on by `kit.js`; without script the field is the plain password field |
| progress-state chip | K1 | `StateChip` (wait, ok, fail) |
| countdown tag | K1 | `CountdownTag` (calm, amber within the hour, red when passed) |
| late text | K1 | `LateText` |
| tint dot | K1 | `TintDot` |
| weekday multi-select chips | K1 | `WeekdayChips` |
| breadcrumb | K1 | `Breadcrumb`, `Crumb` |
| icons bot, coin, calendar, book, cpu, memory, disk | K1 | `Ic.Bot`, `Ic.Coin`, `Ic.Calendar`, `Ic.Book`, `Ic.Cpu`, `Ic.Memory`, `Ic.Disk` (both packs) |
| icon trash | exists | `Ic.Trash` |

## The list of the UI designer (MISSING-PARTS.md)

| Part | State | Where |
|---|---|---|
| tick button at row start | exists | `TickButton` |
| week-square year grid | K2 | |
| capsule segmented "Art" | exists | `Capsule`, `FormSegmented` |
| trash icon button at row end | exists | `RowAction` with `Ic.Trash` |
| date picker field | K2 | with the date, month and time pickers |
| late text | K1 | `LateText` |
| empty state card | exists | `EmptyState` |
| weekday strip with due dots | K2 | |
| toast with Undo | K2 | with `HintAction.Post` (the hint's action as a post, so Undo needs no link) |
| segmented machine chooser | exists | `FormSegmented`, `Capsule` |
| breadcrumb / path bar | K1 | `Breadcrumb` |
| file thumbnail tile | K2 | |
| remote desktop and terminal screens | K2 | |
| QR code and recovery codes | exists | `QrCode`; the codes are a `CopyText` list |
| time picker | K2 | |
| cpu, memory, disk icons | K1 | see above |
| timeline (time rail, blocks by duration, now marker) | K2 | `Timeline` exists for day entries; the time-rail form is K2 |
| week grid | K2 | |
| month and date picker | K2 | |
| per-calendar tint dot | K1 | `TintDot` |
| tri-state select | K2 | |
| weekday multi-select chips | K1 | `WeekdayChips` |
| time-of-day field | K2 | with the time picker |
| icons calendar and book | K1 | |
| undo button on change cards | K2 | with the toast |
| file drop / upload zone | exists | `FileDrop` (the zone of the list is K2 if the designer wants another look) |
| file row with an actions menu | exists | `ListRow` with a `Menu` at the end |
| switch with a long hint | exists | `FormSwitch` with a hint |
| tab bar | exists | `Tabs` |
| apply step list with states | K2 | `Steps` has the flow steps; the check, apply, verify, rollback list with states is K2 |
| live log | K2 | `LiveFeed` exists; the log look is K2 |
| country list | K2 | |

## Slice K2 (not built)

The big interactive ones: timeline with a time rail and a now marker, week grid, date, month and time pickers (and the time-of-day field), file drop zone as a list, live log, terminal screens (remote desktop, extra-key bar, connection state), the week-square year grid, the weekday strip with due dots, a toast with Undo together with `HintAction.Post`, the tri-state select, the apply step list with states, file thumbnail tile, country list. Each needs a decision on script, so none is built ahead.
