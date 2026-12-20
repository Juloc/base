# State of base (2026-12-13, late evening)

The hand-over page for the next chat. One base chief merges; app chats build missing shared parts in base on their own branch (decision 727) and report them; `handover/base-asks.md` is closed (728).

## Where things are

- `main` = v2.0.0. `dev` = **v2.0.1-dev.26** (15 Dec; dev.26 = no re-sign-in for critical steps, a Really? on the same page, the owner's 'Ganz weg', 762; dev.25 = silent hub sign-in and the cross-site frame with a partitioned cookie, 758/759; dev.24 = the owner's look direction from Finanzen, 761; dev.23 = BeforeMigrations, IPersonChanged, SessionReader, legacy people import, from Jularr, 754-757; dev.22 = the AI one-click, statement-only tool door and HubGrantKeys, 751-753; dev.21 = session renewed only on a top-level page load, from JulOS, 750; dev.20 = hub sign-in in its own window for an installed app, 749; dev.19 = the page's actions in the top bar for every app, from Finanzen, the owner's yes, 748; dev.17/18 = own schema `BaseAppOptions.Schema` 746 and base-owned build/App.props and build/Packages.props 747, from Jularr (PR 23); dev.16 = the settings menu of a wide screen, the owner's choice, 745; the old branch settings-part is replaced, not merged; dev.15 = navigation preload in the worker, the owner's choice, 744; dev.14 = the kit class `.full-window`, from Remote, 743; dev.13 = no "new version" note, an update arrives by itself at the next page load, the owner's word, 742; dev.12 = phone row buttons with a plain word keep their padding, from Caddy, 741; dev.11 = PdfRender with PDFtoImage, the owner's yes, 740): dev.7 (short rulebook 728, Outbound BlockOwn 729), dev.8 (GitHub full run only before a merge into dev 730, post and swap 731, bottom sheet 732, MarkChoice symbols 733), dev.9 (Base.Ocr copied into apps), dev.10 (WakeAsk 734, desktop snap/motion/icons 735-737, Swap focus 738, picture derivatives and facts plus the durable job queue with web migration 006 739). Earlier: dev.4 to dev.6 (721-727).
- dev.4 holds decisions 575-620 (gaps 589, 597, 604, 605 unused or held): public Outbound guard and SEC-09 (A1), small public parts, OCR idle release, PdfPages.Count (A2), FileAnswer, HandBack, person-delete veto (A3), Migrator restore in two halves, worker catch filters, template page budget, walkthrough pill check, ClientInfo.Host (A4), card/button/chip/speak options and six icons (B1), feed time, Words, group heads, day list, fold values (B2), the owner's rules 610 (no passkey on an approved dangerous tool), 611 (OPS-01 root with a declared reason), 612 (`via: "card"`), 615 (Clear-Site-Data on sign-out), the GitHub quick check 617/618, 620.
- Every branch had one gate review (Fable) and its confirmed findings fixed before the merge.
- `w-b2-look` (pushed): the wide-page "+" in the flow (B-03), graphite chart series (604), accent list dot (605). They change every app's look: wait for the owner's pictures (C-04). The review found B-03 breaks the side menu and short pages: rework before showing.

## Checks

- The full test run is on GitHub, once before a branch goes into dev: `tools/check-gh.sh` pushes and starts it (`gh workflow run`, decision 730); a push to a work branch starts nothing. While working, run the build and the tests of what changes through devq. No full `tools/check.sh` on the VM when GitHub can run it.
- dev.4's walkthrough fault is fixed: the phone launcher held no room for the dock and the search bar, which the browser read after its first picture (decision 721); the phone's small dialog card grew upward the same way (decision 722, JulOS's access-token revoke page). `WALK_SHIFTINFO=1` now names each moved part's top and height before and after. Still named, not red: base-catalog 42.9 ms (PERF-01, 30 ms); Rechner's "form on /base/catalog cannot be sent without script" (PAGE-01) not seen yet, check it; `LiveChannelTests.A_person_may_have_only_so_many_streams` was red once under load.

## Waiting (C-14)

- `c2-files-paths` (2 of 4 review fixes) and `c2-bundle2` stay stopped with bundle 2.
- Not looked at in a browser: Remote's MarkChoice symbols in the catalogue, NAS's WakeAsk (375/wide, the poll). The walkthrough last ran for dev.7.
- Template: new-app.sh puts a folder `dev/` (screenshots.sh) at the app root, the same name as the branch `dev`, so `git diff dev` is ambiguous in every app (found by Kita): rename it (for example into `tools/`).
- Kita builds A1 (audio file kinds, AudioPlayer) and A2 (print sheet in kit.css, show a printed page first: it changes how every app prints) on its own branches.
- Decision numbers: the next free one is 831 (827 is the state tiles and PanelRow, 828 the ActionsDock, 829 the 720 px edit dialog, 830 the first settings area on a wide screen; 818 to 823 are promised to feat/desk-taskbar; 780 is promised to a branch in flight) (787 stays unused: the guided setup took 796; 760 stays unused: the code-drawn app icons on branch app-icons were rejected by the owner and are parked). App branches that still say 728 to 762 are renumbered at the merge.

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
