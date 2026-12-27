# State of base (27 Dec 2026)

## Now

- `main` = v2.0.0. Newest tag **v2.0.1-dev.140**; `dev` says 2.0.1-dev.141 (untagged).
- A green night tags and lifts every app by itself (`scripts/night-tag.sh`, decision 815); `--hotfix [--only owner/repo]` for a fix an app waits for. Before new public types merge: `scripts/name-clash.sh`.

## Open

- The CSS budget of what every page links is full (`CssPartsTests`): move a part out of `kit.css` instead of adding to it.
- `new-app.sh` puts a folder `dev/` at an app's root, the same name as the branch, so `git diff dev` is ambiguous: rename it.
- Sealing and opening base64 secrets is repeated in several stores: move it to one method of `SecretBox`.

## Next

- The full test run is on GitHub (`tools/check-gh.sh`) before a branch goes into `dev`.
- Larger plans are asked of the owner before work starts; older plans are in the git history.
