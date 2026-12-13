# State of base (2026-12-13, evening)

The hand-over page for the next chat. Two chiefs work here: the first chief (framework, sign-in, rules, releases) and the second chief (app parts, Wave C/D, branches `c2-*`). Asks of the apps: `handover/base-asks.md` (carried by the coordinator), each marked with its chief.

## Where things are

- `main` = v2.0.0 (released 13 Dec). `dev` holds everything of dev.4 and VERSION says 2.0.1-dev.4, but the tag **v2.0.1-dev.4 is NOT set**: the full check was red (see Checks). 2.0.1-dev.1 to dev.3 are GitHub pre-releases.
- dev.4 holds decisions 575-620 (gaps 589, 597, 604, 605 unused or held): public Outbound guard and SEC-09 (A1), small public parts, OCR idle release, PdfPages.Count (A2), FileAnswer, HandBack, person-delete veto (A3), Migrator restore in two halves, worker catch filters, template page budget, walkthrough pill check, ClientInfo.Host (A4), card/button/chip/speak options and six icons (B1), feed time, Words, group heads, day list, fold values (B2), the owner's rules 610 (no passkey on an approved dangerous tool), 611 (OPS-01 root with a declared reason), 612 (`via: "card"`), 615 (Clear-Site-Data on sign-out), the GitHub quick check 617/618, 620.
- Every branch had one gate review (Fable) and its confirmed findings fixed before the merge.
- `w-b2-look` (pushed): the wide-page "+" in the flow (B-03), graphite chart series (604), accent list dot (605). They change every app's look: wait for the owner's pictures (C-04). The review found B-03 breaks the side menu and short pages: rework before showing.

## Checks

- `tools/check-gh.sh` runs the quick check on GitHub (base is public): use it instead of the local queue for quick checks. The full check (walkthrough) runs locally or on the Cubi with `DEVQ_REMOTE_FULL=1`.
- **The one thing between dev and the dev.4 tag:** the full check (13 Dec 17:54, Cubi, 1623 s) is green in build, rules, sync guard, new app, migration, layout, pages and tests (817 s), and red only in the walkthrough: `base-catalog-desk @phone` shift 0.092 and `@phone-dark` 0.057 (limit 0.05, SHELL-02). The same fault is in v2.0.0 (Rechner's full check, this PC at load 50). `WALK_SHIFTINFO=1` names it: at about 870 ms (2.4 s under load) `DIV.tiles l-fav` and `DIV.l-wmore` move by 0.091. `.l-fav` sits at the bottom with `margin-top: auto` (kit.css ~3950), so anything above it on the launcher that grows late (a deferred widget part, an icon) pushes it down. Fix: reserve the height of what arrives late above the favourites (or stop the late growth), then one full check (`WALK_SHIFTINFO=1 DEVQ_REMOTE_FULL=1 devq nice -n 10 <abs path>/tools/check.sh`), then tag dev.4 (`git tag -a v2.0.1-dev.4`, `gh release create --prerelease --verify-tag`) and tell the apps (list in `handover/base-v2.0.0.md` style). Also named, not red: base-catalog needs 42.9 ms (PERF-01, 30 ms). Rechner also saw on v2.0.0: a form on `/base/catalog` cannot be sent without script (PAGE-01) - not seen in this run, check it. `LiveChannelTests.A_person_may_have_only_so_many_streams` was red once under load 55-77: unexplained until it passes on a quiet machine.

## Next, in this order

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
