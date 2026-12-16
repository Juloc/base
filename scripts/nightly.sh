#!/usr/bin/env bash
# The night's hard check (.github/workflows/nightly.yml). Each part writes its result into a report folder; "summary" puts them together.
#
#   scripts/nightly.sh step <report> <label> <command>...       runs the command; red when it fails
#   scripts/nightly.sh walk <report> <label> <walkthrough.sh>   runs the walkthrough (with the desk, as check.sh does) and grades what it found
#   scripts/nightly.sh grade <report> <label> <log> <exit>      grades a walkthrough log that is there already
#   scripts/nightly.sh summary <report> <label>...              writes <report>/summary.md; red when a part is red or a label has no result
#
# <label> starts with the name of the app ("base", "base flows"). The walkthrough reports everything; red at night are: a page wider than its window,
# a table that scrolls the page, a layout shift over 0.05, a console error, a page that did not open and a failed behaviour. Faults that are known
# and wait for their fix stand in scripts/nightly-known.txt, which may only shrink (compared with the file on origin/main, when it is there).
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
known="${NIGHTLY_KNOWN:-$here/nightly-known.txt}"
hard='px wide in a window|a table is wider than the window|the layout jumped while loading|: console: |: did not open|^- behaviour '

# one result: <report>/<label>.part, first line "ok <label>" or "FAIL <label>", then what to read
record() {
  local report="$1" label="$2" verdict="$3" body="$4"
  mkdir -p "$report"
  { echo "$verdict $label"; [ -z "$body" ] || printf '%s\n' "$body"; } >"$report/${label// /-}.part"
  cat "$report/${label// /-}.part"
  [ "$verdict" = ok ]
}

entries() { grep -vE '^[[:space:]]*(#|$)' || true; }

grade() {
  local report="$1" label="$2" log="$3" code="$4" app="${2%% *}" faults new="" seen=0 gone="" line entry hit
  if [ "$code" -ge 2 ] || ! grep -qE '^[0-9]+ views, ' "$log"; then
    record "$report" "$label" FAIL "the walkthrough did not run to its end (exit $code):"$'\n'"$(tail -n 20 "$log")"
    return
  fi
  faults="$(grep -E '^- ' "$log" | grep -vF 'report only)' | grep -E "$hard" || true)"
  local mine; mine="$([ ! -f "$known" ] || entries <"$known" | grep -E "^$app\|" | cut -d'|' -f2-)"
  while IFS= read -r line; do
    [ -n "$line" ] || continue
    hit=0
    while IFS= read -r entry; do
      [ -n "$entry" ] && [[ "$line" == *"$entry"* ]] && { hit=1; break; }
    done <<<"$mine"
    if [ "$hit" -eq 1 ]; then seen=$((seen + 1)); else new+="$line"$'\n'; fi
  done <<<"$faults"
  while IFS= read -r entry; do
    [ -n "$entry" ] && ! grep -qF -- "$entry" <<<"$faults" && gone+="no longer seen, take it off the known list: $app|$entry"$'\n'
  done <<<"$mine"
  local body; body="$(grep -E '^[0-9]+ views, ' "$log"); $seen known hard fault(s), $(printf '%s' "$new" | grep -c .) new."
  [ -z "$new" ] || body+=$'\n'"$(printf '%s' "$new" | head -n 40)"
  [ -z "$gone" ] || body+=$'\n'"$(printf '%s' "$gone")"
  if [ -z "$new" ]; then record "$report" "$label" ok "$body"; else record "$report" "$label" FAIL "$body"; fi
}

# the known list only shrinks: an entry that origin/main's file does not have is red
shrinks() {
  local report="$1" root added
  root="$(cd "$here/.." && pwd)"
  git -C "$root" cat-file -e origin/main:scripts/nightly-known.txt 2>/dev/null || return 0
  added="$(grep -vxF -f <(git -C "$root" show origin/main:scripts/nightly-known.txt | entries) <(entries <"$known") || true)"
  [ -z "$added" ] || record "$report" "base known-list" FAIL "the list of known faults grew; it may only shrink:"$'\n'"$added"
}

cmd="${1:-}"; [ $# -eq 0 ] || shift
case "$cmd" in
  step)
    report="$1"; label="$2"; shift 2
    mkdir -p "$report"; log="$report/${label// /-}.log"
    if "$@" >"$log" 2>&1; then record "$report" "$label" ok "$(grep -E '^(check|flows): |^ok   ' "$log" | tail -n 12)"
    else record "$report" "$label" FAIL "$(tail -n 30 "$log")"; fi ;;
  walk)
    report="$1"; label="$2"; walk="$3"
    mkdir -p "$report"; log="$report/${label// /-}.log"; code=0
    WALK_APP_ARGS="${WALK_APP_ARGS:---desk-demo}" "$walk" >"$log" 2>&1 || code=$?
    pictures="$(sed -n 's/^Pictures: \(.*\) (look at them.*/\1/p' "$log" | tail -n 1)"
    [ -z "$pictures" ] || [ ! -d "$pictures" ] || cp -r "$pictures" "$report/${label// /-}-pictures"
    grade "$report" "$label" "$log" "$code" ;;
  grade) grade "$@" ;;
  summary)
    report="$1"; shift
    mkdir -p "$report"; red=()
    shrinks "$report" >/dev/null || true
    for label in "$@"; do
      part="$report/${label// /-}.part"
      [ -f "$part" ] || record "$report" "$label" FAIL "no result: its job stopped before this part" >/dev/null
    done
    for part in "$report"/*.part; do
      read -r verdict label <"$part"
      [ "$verdict" = ok ] || red+=("$label")
    done
    if [ "${#red[@]}" -eq 0 ]; then status="nightly: green ($# parts)"; else status="nightly: red ($(IFS=';'; echo "${red[*]}" | sed 's/;/, /g'))"; fi
    { echo "$status"; for part in "$report"/*.part; do echo; echo "## $(head -n 1 "$part")"; [ "$(wc -l <"$part")" -le 1 ] || { echo; echo '```'; tail -n +2 "$part"; echo '```'; }; done; } >"$report/summary.md"
    echo "$status"
    [ "${#red[@]}" -eq 0 ] ;;
  *) echo "usage: nightly.sh step|walk|grade|summary <report> ..." >&2; exit 2 ;;
esac
