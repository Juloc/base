#!/usr/bin/env bash
# Proves tools/kit-override.py (KIT-07, decision 1120) on a tiny made-up app in a temp folder: what is the app's own passes, what changes a part of the kit is named and fails, the list only shrinks; and that the app's own CSS only shrinks (decision 1133).
#   scripts/test-kit-override.sh
set -uo pipefail
src="$(cd "$(dirname "$0")/.." && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
app="$tmp/app"; css="$app/src/App/app.css"; list="$app/scripts/kit-overrides.txt"; own="$app/scripts/own-css.txt"; failed=()
mkdir -p "$app/src/App/bin" "$app/scripts"; echo 999 >"$own"; run() { out="$(python3 -I "$src/tools/kit-override.py" --root "$app" "$@" 2>&1)"; rc=$?; }
check() { local n="$1"; shift; if "$@"; then echo "  ok   $n"; else echo "  FAIL $n"; echo "$out" | sed 's/^/       /'; failed+=("$n"); fi; }
printf '%s\n' ':root { --accent: #123456; }' '.my-board { display: grid; }' '.my-board > b { color: red; }' '.my-board:has(> .btn) { gap: 1px; }' '@keyframes x { from { top: 0; } }' 'b-mine { display: block; }' '/* .btn { top: 0 } */' >"$css"
echo '.btn { color: red; }' >"$app/src/App/bin/app.css"
run; check "tokens and what is the app's own pass" test "$rc" -eq 0
for bad in '.btn { color: red; }' '.my-board .btn { color: red; }' '.my-board, .sheet-foot { gap: 1px; }' '@media (max-width: 599px) { .sheet > .sheet-body { padding: 0; } }' 'button { color: red; }' '.my-board { color: red !important; }' '.btn:hover { top: 1px; }' '.my-board :is(.btn, .card) { top: 0; }'; do
  cp "$css" "$tmp/keep"; echo "$bad" >>"$css"; run; check "red: $bad" test "$rc" -eq 1; cp "$tmp/keep" "$css"; done
echo '.btn { color: red; }' >>"$css"; run --write; run; check "an old one on the list passes" test "$rc" -eq 0
echo '.card { color: red; }' >>"$css"; run; check "a new one beside it fails" test "$rc" -eq 1 -a "$(grep -c NEW <<<"$out")" -eq 1
run --write; check "--write never adds to a list that is there" test "$(cat "$list")" = "$(printf 'src/App/app.css\t.btn')"
grep -v '^\.\(btn\|card\)' "$css" >"$tmp/keep"; cp "$tmp/keep" "$css"; run; check "one that is gone is named, not red" test "$rc" -eq 0 -a -n "$(grep '1 gone' <<<"$out")"
run --write; check "--write takes it out" test ! -s "$list"
# the app's own CSS: counted in declarations, so a comment or another layout of the file changes nothing
printf '%s\n' '.my-a { color: red; top: 0 }' '@media (min-width: 9px) { .my-a:hover { left: 0; } }' >"$css"; rm "$own"; run; check "without a number on file any own CSS is red" test "$rc" -eq 1
run --write; check "--write notes what is there" test "$(cat "$own")" = 3
printf '%s\n' '/* a: b; */ .my-a {' '  color: red;' '  top: 0;' '}' '@media (min-width: 9px) {' '  .my-a:hover { left: 0 } }' >"$css"; run; check "the same in more lines passes" test "$rc" -eq 0
echo '.my-b { gap: 1px; }' >>"$css"; run; check "one declaration more is red" test "$rc" -eq 1 -a -n "$(grep '1 more than allowed (3)' <<<"$out")"
run --write; check "--write never raises the number" test "$(cat "$own")" = 3
echo '.my-a { color: red; }' >"$css"; run; check "less passes and is named" test "$rc" -eq 0 -a -n "$(grep '2 fewer' <<<"$out")"
run --write; check "--write lowers it" test "$(cat "$own")" = 1
[ ${#failed[@]} -eq 0 ] && echo "test-kit-override: green" || { echo "test-kit-override: red (${#failed[@]})"; exit 1; }
