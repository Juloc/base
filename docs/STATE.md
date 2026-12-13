# State of base (2026-12-13, evening)

The hand-over page for the next chat. Two chiefs work here: the first chief (framework, sign-in, rules, releases) and the second chief (app parts, Wave C/D, branches `c2-*`). Asks of the apps: `handover/base-asks.md` (carried by the coordinator), each marked with its chief.

## Where things are

- `main` = v2.0.0. `dev` = **v2.0.1-dev.6** (13 Dec evening): dev.4 (launcher and phone dialog shifts, 721/722), dev.5 (the second chief's bundle 1), dev.6 (the owner's course change: the check blocks only on build, tests and security, 725; PAGE-01 script for Remote, desktop and where it makes much sense, 726; app chats build shared parts in base on their own branch, merged the same day, nothing twice, 727).
- dev.4 holds decisions 575-620 (gaps 589, 597, 604, 605 unused or held): public Outbound guard and SEC-09 (A1), small public parts, OCR idle release, PdfPages.Count (A2), FileAnswer, HandBack, person-delete veto (A3), Migrator restore in two halves, worker catch filters, template page budget, walkthrough pill check, ClientInfo.Host (A4), card/button/chip/speak options and six icons (B1), feed time, Words, group heads, day list, fold values (B2), the owner's rules 610 (no passkey on an approved dangerous tool), 611 (OPS-01 root with a declared reason), 612 (`via: "card"`), 615 (Clear-Site-Data on sign-out), the GitHub quick check 617/618, 620.
- Every branch had one gate review (Fable) and its confirmed findings fixed before the merge.
- `w-b2-look` (pushed): the wide-page "+" in the flow (B-03), graphite chart series (604), accent list dot (605). They change every app's look: wait for the owner's pictures (C-04). The review found B-03 breaks the side menu and short pages: rework before showing.

## Checks

- `tools/check-gh.sh` runs the quick check on GitHub (base is public): use it instead of the local queue for quick checks. The full check (walkthrough) runs locally or on the Cubi with `DEVQ_REMOTE_FULL=1`.
- dev.4's walkthrough fault is fixed: the phone launcher held no room for the dock and the search bar, which the browser read after its first picture (decision 721); the phone's small dialog card grew upward the same way (decision 722, JulOS's access-token revoke page). `WALK_SHIFTINFO=1` now names each moved part's top and height before and after. Still named, not red: base-catalog 42.9 ms (PERF-01, 30 ms); Rechner's "form on /base/catalog cannot be sent without script" (PAGE-01) not seen yet, check it; `LiveChannelTests.A_person_may_have_only_so_many_streams` was red once under load.

## Next, in this order

0. Bundle 2 stays stopped (the owner). Its unchecked merge is on origin/c2-bundle2; c2-files-paths has 2 of 4 review fixes. App chats finish such branches themselves under 727 (To-Do takes c2-swap; the JulOS chief builds desk/zones in DeskFrame: do not touch DeskFrame meanwhile). Of the plan for a smaller base only cuts 1 (rules become a short guide), 4 (check = build, tests, security; done in 725) and 5 (no ask lists) apply; nothing moves out of base.
1. dev.5 (first chief): Outbound for Remote (refuse loopback, link-local and the container's own subnets read at start; admin exception list of IP/CIDR[:port]; raw TCP), `SqlTx.AfterCommit` (JulOS HAD-03), groups (the owner: a person sees only the names of their own group; base gets groups, an admin page and an own-group directory), Jularr stage 1 gaps G1-G6 (G1 and G6 are owner questions).
2. Then the search plan B1 (`docs/PLAN-SEARCH.md`), the embed slice for the AI gateway.
3. Base64 seal/open is still repeated in AppConnectionStore, UserStore, HubSettings, HubFlowStore, HubKeys: move them to `SecretBox.SealText/OpenText`.
4. The catalogue page budget is 500 kB and nearly full: decide a split.

## Owner questions open

- Jularr G1: how imported password-only people sign in the first time (AUTH-06 needs a second factor).
- The look of `w-b2-look` (pictures first).
- CODE-06 for Jularr's built browser code: "later".

## Only on this PC

Nothing needed: worktrees under `.claude/worktrees/` hold only pushed branches; scratch logs in the session scratchpad.
