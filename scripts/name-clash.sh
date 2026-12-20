#!/usr/bin/env bash
# Before a new public type name of the base reaches the apps: finds every app of the list that declares a type of the same name. A file that
# imports both namespaces no longer compiles (CS0104); on 19 Dec the new Base.Ui.ItemHead broke todo's own Todo.Components.ItemHead (decision 815, tooling).
#
#   scripts/name-clash.sh [<from-ref>] [--list file]
#
# from-ref defaults to the newest tag v* reachable from HEAD. New names: the public types declared under src/ at HEAD and not at from-ref (git, not the
# working tree; generics stripped). For each, GitHub code search (gh search code) in the owner's repositories (the owner is the first line of the list,
# default ~/.config/base/apps.txt, never in a repository). A match counts only when its repository is on the list and is not the base itself, its path
# does not start with base/ (an app's vendored copy), and a text match reads (class|record|struct|enum|interface) Name.
# Code search allows about 10 calls a minute: 7 s between names; more than 20 names get a note.
# Output: "Name: owner/repo path" per clash, last line "name clash: none (<n> new names)" or "name clash: <k> (names)".
# Exit 0 no clash, 1 clashes, 2 cannot run. For tests: NAME_CLASH_SEARCH_CMD <name> replaces the gh call (prints the same JSON); NAME_CLASH_PAUSE (seconds, default 7).
set -uo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
from=""; list="$HOME/.config/base/apps.txt"
usage() { echo "usage: name-clash.sh [<from-ref>] [--list file]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --list) [ $# -ge 2 ] || usage; list="$2"; shift ;;
    -*) usage ;;
    *) [ -z "$from" ] || usage; from="$1" ;;
  esac
  shift
done
command -v jq >/dev/null || { echo "error: jq is needed" >&2; exit 2; }
[ -f "$list" ] || { echo "error: no list at $list" >&2; exit 2; }
repos=(); while read -r r _; do case "$r" in ''|'#'*) continue ;; esac; repos+=("$r"); done < "$list"
[ "${#repos[@]}" -gt 0 ] || { echo "error: no app in $list" >&2; exit 2; }
owner="${repos[0]%%/*}"
if [ -z "$from" ]; then
  from="$(git -C "$here" describe --tags --match 'v*' --abbrev=0 HEAD 2>/dev/null)" || { echo "error: no tag v* reachable from HEAD" >&2; exit 2; }
fi
git -C "$here" rev-parse -q --verify "$from^{commit}" >/dev/null || { echo "error: unknown ref $from" >&2; exit 2; }

decl='^[[:space:]]*public[[:space:]]+((sealed|static|abstract|partial|readonly|record|unsafe|ref)[[:space:]]+)*(class|record|struct|enum|interface)([[:space:]]+(struct|class))?[[:space:]]+[A-Za-z_][A-Za-z0-9_]*'
names() { # ref: the public type names under src/ at that ref
  git -C "$here" grep -hoE "$decl" "$1" -- src 2>/dev/null | sed -E 's/^.*[[:space:]]([A-Za-z_][A-Za-z0-9_]*)$/\1/' | sort -u
}
new=(); mapfile -t new < <(comm -13 <(names "$from") <(names HEAD))
n="${#new[@]}"
[ "$n" -le 20 ] || echo "note: $n new names; code search allows about 10 calls a minute, this takes about $(( n * 7 / 60 + 1 )) minutes"

search() {
  if [ -n "${NAME_CLASH_SEARCH_CMD:-}" ]; then "$NAME_CLASH_SEARCH_CMD" "$1"
  else gh search code "$1" --owner "$owner" --language "C#" --json repository,path,textMatches --limit 100; fi
}
clashes=(); lines=(); first=1
for name in "${new[@]}"; do
  [ "$first" = 1 ] || sleep "${NAME_CLASH_PAUSE:-7}"; first=0
  json="$(search "$name")" || { echo "error: the search for $name failed" >&2; exit 2; }
  jq -e 'type == "array"' <<< "$json" >/dev/null 2>&1 || { echo "error: the search for $name gave no list" >&2; exit 2; }
  found=0
  while IFS=$'\t' read -r repo path; do
    [ -n "$repo" ] || continue
    [ "${repo#*/}" != base ] || continue
    case "$path" in base/*) continue ;; esac
    printf '%s\n' "${repos[@]}" | grep -qxF "$repo" || continue
    lines+=("$name: $repo $path"); found=1
  done < <(jq -r --arg re "(class|record|struct|enum|interface)[[:space:]]+$name([^A-Za-z0-9_]|$)" '
      .[] | select([.textMatches[]?.fragment // empty | test($re)] | any)
          | [(.repository.nameWithOwner // .repository.fullName // ""), .path] | @tsv' <<< "$json")
  [ "$found" = 0 ] || clashes+=("$name")
done
[ "${#lines[@]}" -eq 0 ] || printf '%s\n' "${lines[@]}"
if [ "${#clashes[@]}" -eq 0 ]; then echo "name clash: none ($n new names)"; exit 0; fi
echo "name clash: ${#clashes[@]} ($(IFS=,; echo "${clashes[*]}" | sed 's/,/, /g'))"; exit 1
