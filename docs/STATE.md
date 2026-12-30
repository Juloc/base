# State of base (31 Dec 2026)

## Now

- `main` = v2.0.0 (and one test mend). Newest tag **v2.0.1-dev.190**; `dev` says 2.0.1-dev.191 (untagged).
- Branch `feat/round-191`, not yet in `dev` (`jularr` merged in: `ColorChoice.Apart`, 1167): one condition "this person's access holds" (`PersonAccess`, 1171), `[NotSecret]` for a digest in a tool's answer (1168), app pictures through the outbound guard, `docs/parts.json` gone (1169), mends for the night.
- A green night tags and lifts every app by itself (`scripts/night-tag.sh`, decision 815); `--hotfix [--only owner/repo]` for a fix an app waits for. Before new public types merge: `scripts/name-clash.sh`.

## The night

It was red on 30 Dec. Mended on the branch: the taskbar's pinned machines appearing after the load, the walk of the start app without its desk, and (already in `dev`) two counts in the catalogue. **Still open, in JulOS:** on its page `/settings/ai-julos` the key "Try again" is seen only after the apps were asked, which the walk counts as a part that appears.

## Open

- A block of one name keeps its password sign-in shut (audit of 30 Dec, row 7); files too large and lines too long (row 8).
- The people list shows a person the hub ended as active.
- The CSS budget of what every page links is full (`CssPartsTests`): move a part out of `kit.css` instead of adding to it.
- `new-app.sh` puts a folder `dev/` at an app's root, the same name as the branch, so `git diff dev` is ambiguous: rename it.
- `AppConnectionStore`, `HubKeys` and `HubSettings` open a sealed text by hand; `SecretBox.OpenText` does it.

## Next

- Lifting an app: write "active person" through `PersonAccess` (`check-app.sh` names the places), mark a digest the next call needs.
