# The family's patterns (draft for the owner, 12 December 2026)

One way for each kind of step, in every app and on the desk. A person who has learned it once in one app finds it the same in all others. It builds on the rules the owner already chose (UI-10 to UI-28, decisions 421, 424, 465) and closes the gaps the user test of 12 December found (several ways for one thing, extra pages that hold one button, side panels in one app and sub-pages in another). Mockups at 375 and 1440 px: [patterns/](patterns/).

**Rule of thumb.** Show more of what is on screen: expand in place. A short task that ends where it began: a dialog. A long task, or something a person wants to link to or find in the menu: a page. Never two ways for the same thing, and no page that only holds one button.

## P1 · A list of things to open

Items, files, sessions, routes, apps and windows are all one list, the same everywhere.

- **PC:** an explorer table (UI-17): one row a thing, its state in words, sortable, one toolbar above it (search, filters, Select).
- **Phone:** two-line rows (UI-23): the name, then the most important fact; the one quick action (tick, switch) at the right.
- **Opening** a row shows its details (P2). Row actions are in the row's "⋯" (and visible on a PC, UI-19).
- **The main action** ("+ New") is in the action pill at the bottom on a phone and at the right of the page head on a PC (UI-25), never floating in the middle.
- **The desk** follows the same pattern: the open windows of all apps are one list (the taskbar on a PC, the recents on a phone). An app's own sub-things, such as Remote's sessions, appear as pills of that app in the taskbar (decision 475), not as a second bar of its own.

![P1 at 375](patterns/p1-list-375.jpg) ![P1 at 1440](patterns/p1-list-1440.png) ![P1 at 375, dark](patterns/p1-list-375-dark.jpg)

## P2 · Details of one item

- **PC:** a click on the row opens the side panel on the right (UI-22) with the facts and the actions. The list stays.
- **Phone:** the same content as a full page, reached by the way back at the top left.
- **One way only:** the panel and the phone page are the same view at the same address (`?panel=<id>`). There is no second detail page beside the panel.
- **Expand in place** instead of a panel only where a thing has at most three extra facts and no actions of its own, for example a log line or a notification.

![P2 at 375](patterns/p2-detail-375.jpg) ![P2 at 1440](patterns/p2-detail-1440.png)

## P3 · Editing

- **One value** (a name, a switch, a date): changed in place, saved at once, with a short "Saved" and an Undo.
- **A few fields (up to about six):** a dialog over the list or the panel. On a PC it is centred; on a phone it is a sheet from the bottom. Its foot is one row: Cancel, then the main button at the right. Delete stays out of the edit dialog and goes into the item's "⋯".
- **A long form, several steps or an upload:** its own page with the way back, saved by the action pill (UI-26).
- **New** uses the same form as editing.

![P3 at 375](patterns/p3-edit-375.jpg) ![P3 at 1440](patterns/p3-edit-1440.png) ![P3 at 375, dark](patterns/p3-edit-375-dark.jpg)

## P4 · Confirming

- **A step that can be undone** (delete to the bin, tick off, hide, move) needs no question. It happens at once, and a toast says what happened with **Undo** for about eight seconds.
- **A step that cannot be undone** (delete for good, sign out other devices, uninstall, a key change) gets a small dialog that names the thing ("Delete 'Water the plants' for good?") and one button with the action's own name ("Delete for good"). That button is the confirmation (decision 465): there is no second page and no typing.
- **Several items** are counted and named in the question ("Delete 3 entries for good: …").

![P4 at 375](patterns/p4-confirm-375.jpg) ![P4 at 1440](patterns/p4-confirm-1440.png)

## P5 · Choosing

- **One of two:** a switch, if the choice is on or off.
- **One of up to five:** a segmented control. On a phone it uses its own row and never breaks a word.
- **One of many:** a dropdown with search, or a list with one tick if the choices need room.
- **Several of a list:** tick boxes in rows. Choosing rows of a list starts with **Select**; the action pill then shows the count and the actions for the selection.
- **A place in the app:** the menu (the side menu on a PC, the pill on a phone with at most five places and "More"). Sub-parts of a page are tabs at the top of the page (UI-11), never extra menu entries.

![P5 at 375](patterns/p5-choose-375.jpg) ![P5 at 1440](patterns/p5-choose-1440.png)

## P6 · Where things are

- **Settings, notifications and the account** are behind the ⋮ on a phone and in the foot of the menu on a PC (decision 470, UI-16).
- **The way back** has one fixed place: top left (UI-13).
- **A message about what just happened** is a toast: at the top on a phone, at the bottom right on a PC. It never covers the pill or the button just pressed.

![P6 at 375](patterns/p6-where-375.jpg) ![P6 toast at 375](patterns/p6-where-toast-375.jpg) ![P6 at 1440](patterns/p6-where-1440.png)

## What changes in the apps (when the owner says yes)

- **Sub-pages beside a side panel go away.** Docker's and Caddy's detail sub-pages become the panel (P2).
- **Edit pages with a few fields become dialogs.** The start app's "Edit entry" and To-Do's quick add are examples (P3).
- **Confirm pages for steps that can be undone go away.** An Undo toast replaces them (P4); base gets the Undo toast as a part.
- **Remote's own pill bar for its sessions** becomes pills in the desk's taskbar (P1, decision 475).
- **A floating round "+"** moves into the action pill on a phone and into the page head on a PC (P1).
