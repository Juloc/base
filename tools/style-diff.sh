#!/usr/bin/env bash
# The style-diff check of the UI layer plan (docs/PLAN-UI-LAYER.md, step 1): proves that a CSS move changes nothing visible. It writes the computed style of every element of the catalogue, the door and the real
# desktop (/base/catalog/desk with its windows, dock, start menu and, on a phone, launcher) at 375 and 1440 px, light and dark, for a clean checkout of <git ref> and for the working tree, and compares the two.
#
#   tools/style-diff.sh [<git ref>]      default origin/dev; the working tree is compared with that ref
#   tools/style-diff.sh --approved [<report folder>]
#                                        the night's "visible changes not yet released" (quality plan, day 3): the ref is the newest stable tag (vX.Y.Z, no -dev; the last release the owner approved). Report only, it always exits 0
#                                        (a run that failed says so in its output). Writes <report folder>/approved-report.md (default ./style-approved): one line per differing case "page@view" with how many elements and
#                                        the first property that differs, and a picture of the working tree's case (<case>.png, the 40 with most changed elements); only the light phone and wide views are dumped (half the time, about 15 minutes). scripts/nightly.sh info passes the "report: " lines on to summary.md.
#
# Prints "style-diff: 0 differences", or the number of differing elements and the first 40 lines (case, element path, property, before, after) and exits 1. Exit 2: a run itself failed. Exit 3: it cannot run here.
# The two runs are the walkthrough's style mode (walkthrough.sh --styles; the header of walkthrough.cs says what is written and what is made equal on purpose: motion reduced, fonts loaded, the browser's clock fixed).
# The ref is checked out as a throwaway worktree in the scratch folder, with the walkthrough tool of THIS checkout copied into it (an older ref has no style mode), and is removed again. It takes about as long as two
# walkthroughs (each builds the app and starts a throwaway PostgreSQL); STYLE_KEEP=<folder> keeps the two dumps there. Like the walkthrough it runs in one slot of devq (C-08).
set -uo pipefail
if [ -z "${DEVQ_HELD:-}" ] && command -v devq >/dev/null 2>&1; then exec devq env DEVQ_HELD=1 nice -n 10 bash "$0" "$@"; fi
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
approved=0; outdir=""
if [ "${1:-}" = --approved ]; then
  approved=1; outdir="${2:-$PWD/style-approved}"; mkdir -p "$outdir" && outdir="$(cd "$outdir" && pwd)"
  ref="$(git -C "$root" tag --list 'v*' --sort=-v:refname | grep -v -- -dev | head -n 1)"
  [ -n "$ref" ] || { echo "report: no stable tag (vX.Y.Z) in this checkout: nothing to compare with (fetch the tags)"; exit 0; }
else
  ref="${1:-origin/dev}"
fi
# the approved comparison is report only: whatever fails is said, never red
die() { echo "style-diff: $2" >&2; [ "$approved" -eq 1 ] && { echo "report: the approved comparison could not run: $2"; exit 0; }; exit "$1"; }
cd "$root" || exit 3
git rev-parse --verify --quiet "$ref^{commit}" >/dev/null || die 3 "'$ref' is not a commit of this repository"

scratch="$(mktemp -d "${TMPDIR:-/tmp}/style-diff.XXXXXX")"
tree="$scratch/ref"
cleanup() { git -C "$root" worktree remove --force "$tree" >/dev/null 2>&1; git -C "$root" worktree prune >/dev/null 2>&1; rm -rf "$scratch"; }
trap cleanup EXIT
git worktree add --detach "$tree" "$ref" >/dev/null 2>&1 || die 3 "the worktree of '$ref' could not be made"
# the same tool measures both sides
cp "$here/walkthrough.sh" "$here/walkthrough.cs" "$here/probe-db.sh" "$here/browser.sh" "$tree/tools/" || die 3 "the tool could not be copied"

for side in before after; do
  if [ "$side" = before ]; then dir="$tree"; else dir="$root"; fi
  echo "style-diff: writing the style of $side ($([ "$side" = before ] && echo "$ref" || echo "the working tree"))" >&2
  # the same arguments for both: the second run needs no build of its own tool
  # the pictures of the cases only on the working tree's side, and only for the approved comparison
  WALK_STYLE_VIEWS="$([ "$approved" -eq 1 ] && echo phone-light,wide-light)" WALK_STYLE_SHOTS="$([ "$approved" -eq 1 ] && [ "$side" = after ] && echo 1)" bash "$dir/tools/walkthrough.sh" --styles "$scratch/$side" >"$scratch/$side.log" 2>&1 || { tail -n 25 "$scratch/$side.log" >&2; die 2 "the style run of the $side side failed"; }
  n="$(find "$scratch/$side" -name '*.txt' | wc -l)"
  [ "$n" -gt 0 ] || die 2 "the $side run wrote no file"
done

# the files of both sides: a case that exists on one side only is a difference
mapfile -t names < <( (cd "$scratch/before" && ls -1 *.txt; cd "$scratch/after" && ls -1 *.txt) | sort -u)
report="$scratch/report.txt"; : > "$report"
for f in "${names[@]}"; do
  c="${f%.txt}"
  if [ ! -f "$scratch/before/$f" ]; then printf '%s\t(the whole case)\t-\t-\tonly in the working tree\n' "$c" >> "$report"; continue; fi
  if [ ! -f "$scratch/after/$f" ]; then printf '%s\t(the whole case)\t-\tonly in %s\t-\n' "$c" "$ref" >> "$report"; continue; fi
  cmp -s "$scratch/before/$f" "$scratch/after/$f" && continue
  # the changed lines only, then one report line per element and property
  diff --unchanged-line-format= --old-line-format='-%L' --new-line-format='+%L' "$scratch/before/$f" "$scratch/after/$f" \
    | awk -F'\t' -v case_="$c" '
        { sign = substr($1, 1, 1); path = substr($1, 2); line[sign, path] = $0; if (!(path in seen)) { seen[path] = 1; order[++n] = path } }
        END {
          for (i = 1; i <= n; i++) {
            p = order[i]; delete a; delete b
            if (("-", p) in line) { split(line["-", p], x, "\t"); for (k = 2; k in x; k++) { eq = index(x[k], "="); a[substr(x[k], 1, eq - 1)] = substr(x[k], eq + 1) } }
            if (("+", p) in line) { split(line["+", p], y, "\t"); for (k = 2; k in y; k++) { eq = index(y[k], "="); b[substr(y[k], 1, eq - 1)] = substr(y[k], eq + 1) } }
            if (!(("-", p) in line)) { printf "%s\t%s\t(element)\t-\tonly after\n", case_, p; continue }
            if (!(("+", p) in line)) { printf "%s\t%s\t(element)\tonly before\t-\n", case_, p; continue }
            any = 0
            for (k in a) if (!(k in b) || a[k] != b[k]) { printf "%s\t%s\t%s\t%s\t%s\n", case_, p, k, a[k], (k in b) ? b[k] : "(the parent'"'"'s)"; any = 1 }
            for (k in b) if (!(k in a)) { printf "%s\t%s\t%s\t%s\t%s\n", case_, p, k, "(the parent'"'"'s)", b[k]; any = 1 }
            if (!any) printf "%s\t%s\t(line)\t-\t-\n", case_, p
          }
        }' >> "$report"
done

if [ -n "${STYLE_KEEP:-}" ]; then mkdir -p "$STYLE_KEEP" && cp -r "$scratch/before" "$scratch/after" "$STYLE_KEEP/"; fi
total="$(wc -l < "$report")"
if [ "$approved" -eq 1 ]; then
  # one pass over the differences: per case (page-size-scheme) how many elements differ and the first change; then the changes seen in most cases
  md="$outdir/approved-report.md"; rm -f "$outdir"/*.png
  stats="$scratch/stats.tsv"
  awk -F'\t' '
    !(($1, $2) in e) { e[$1, $2] = 1; n[$1]++ }
    !($1 in first) { first[$1] = $3 " " $4 " -> " $5 }
    !(($1, $3, $4, $5) in pc) { pc[$1, $3, $4, $5] = 1; sig[$3 " " $4 " -> " $5]++ }
    END { for (c in n) { v = ""; page = c; if (match(c, /-(phone|wide)-(light|dark)$/)) { v = substr(c, RSTART + 1); page = substr(c, 1, RSTART - 1) } printf "C\t%s\t%s\t%s\t%d\t%s\n", c, page, v, n[c], first[c] }
          for (x in sig) printf "S\t%d\t%s\n", sig[x], x }' "$report" > "$stats"
  count="$(grep -c '^C' "$stats")"
  { echo "# Visible changes not yet released: the start app now against $ref"; echo; } > "$md"
  if [ "$count" -eq 0 ]; then echo "report: 0 differences against $ref: nothing visible has changed since the last release" | tee -a "$md"; exit 0; fi
  {
    echo "report: $count case(s) (page@view) look different from $ref; pictures of the working tree: approved/<case>.png in the artifact (the 40 with most changed elements); all cases: approved-report.md"
    echo "report: the changes seen in most cases (cases, property, before -> after):"
    grep '^S' "$stats" | sort -t$'\t' -k2,2nr | head -n 5 | awk -F'\t' '{ printf "report:   %d  %s\n", $2, substr($3, 1, 110) }'
    echo "report: the cases with most changed elements (page@view: elements; first change):"
  } | tee -a "$md"
  grep '^C' "$stats" | sort -t$'\t' -k5,5nr | awk -F'\t' '{ printf "- %s@%s: %d element(s); %s\n", $3, $4, $5, substr($6, 1, 90) }' > "$scratch/cases.txt"
  head -n 25 "$scratch/cases.txt" | sed 's/^/report: /'
  [ "$count" -le 25 ] || echo "report: ... and $((count - 25)) more in approved-report.md"
  { echo; echo "All cases:"; cat "$scratch/cases.txt"; } >> "$md"
  grep '^C' "$stats" | sort -t$'\t' -k5,5nr | head -n 40 | while IFS=$'\t' read -r _ c _; do [ ! -f "$scratch/after/$c.png" ] || cp "$scratch/after/$c.png" "$outdir/$c.png"; done
  cp "$report" "$outdir/approved-differences.tsv"
  exit 0
fi
if [ "$total" -eq 0 ]; then echo "style-diff: 0 differences"; exit 0; fi
elements="$(cut -f1,2 "$report" | sort -u | wc -l)"
echo "style-diff: $total differences in $elements elements (case, element, property, before, after; the first 40)"
head -n 40 "$report"
exit 1
