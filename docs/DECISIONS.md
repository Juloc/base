# Decisions

One line per decision since 728 (the owner, 13 Dec 2026): the number, what was decided, and *Why:* in a few words. Decisions 1 to 727 are frozen in `docs/history/DECISIONS-1-to-727.md` (search it with `grep -n '^574\. '`).

728. RULES.md is a short guide: MUST only for the security rules (with their tests), every other rule one GUIDE sentence; the long texts are in `docs/history/RULES-2.0.1-dev.6.md`; decisions are one line from now on and 1 to 727 are frozen in the history; the ask list `handover/base-asks.md` is closed (app chats build shared parts in base, 727). *Why:* the owner chose cuts 1, 4 and 5 of the plan for a smaller base (13 Dec): "Stark kürzen".
729. A desktop window snaps like Windows 11 (halves, quarters, thirds; a picker under the maximise button); the zone is the window's state (`DeskWindow.States`), no chosen layout is kept apart. *Why:* the owner asked for Windows 11, not FancyZones; one state per window keeps the saved desk simple.
730. A dragged desktop window moves by `translate` in a `requestAnimationFrame` and is written back on drop; snap, maximise, restore and minimise are CSS transitions, off under reduced motion. *Why:* the old move rewrote left and top on every pointer event; a resize cannot be a transform (it would distort the content), so it is written once a frame.
731. The wall's icons may stand in any cell of a 32 by 24 grid of 96 px cells, kept per device (`desk.icons`, `ChangeDesk` kind `icons`, classes `ic-c<n> ic-r<n>`); `ChangeDesk` refuses cells outside the grid, two icons in a cell, an app twice and an app the host does not list. *Why:* the owner wants a desktop that behaves like a real one; the policy forbids style attributes and classes also show without script.

