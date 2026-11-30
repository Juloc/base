#!/usr/bin/env bash
# Shows how far an app is from the base: its copy of the base against the version it was taken from and against this repository,
# and a few rules that can be checked from the files alone.
#
#   scripts/check-app.sh <app folder> [--head] [--major] [--pre]
#
# The copy is compared with the newest stable release (tag vX.Y.Z) of its own major version (the first number of base/VERSION); when a
# newer major exists one line says so. --major compares with the highest major, --pre also takes pre-release tags, --head takes this
# working tree as it is.
# Exit code 0: clean (the base may still be newer; that is said, not failed). 1: files of the base were edited in the app, or a rule is broken.
set -uo pipefail
source "$(dirname "$0")/lib.sh"

app="${1:-}"; [ $# -eq 0 ] || shift
source_mode=release; cross=0; pre=""
for a in "$@"; do
  case "$a" in --head) source_mode=head ;; --major) cross=1 ;; --pre) pre=pre ;; *) fail "unknown argument: $a" ;; esac
done
[ -n "$app" ] && [ -d "$app" ] || fail "usage: check-app.sh <app folder> [--head] [--major] [--pre]"
app="$(cd "$app" && pwd)"
[ -f "$app/base/MANIFEST" ] || fail "$app has no base/MANIFEST: it was not made with new-app.sh"

problems=0
note() { printf '  %s\n' "$*"; }
bad() { printf '  %-8s %s\n' "$1" "$2"; problems=$((problems + 1)); }

app_version="$(tr -d '[:space:]' < "$app/base/VERSION")"
use_source "$source_mode" "$([ "$cross" -eq 1 ] && echo any || base_major "$app_version")" "$pre"
repo_version="$(tr -d '[:space:]' < "$BASE_SRC/VERSION")"
echo "App:  $app"
echo "Base: copy is $app_version, the base is $repo_version ($BASE_FROM)"
major_hint
# how many releases the copy is behind: said loudly from three on, not failed (an app syncs when its owner says so)
missed="$(git -C "$BASE_ROOT" tag -l 'v[0-9]*' --sort=v:refname 2>/dev/null | grep -E "$BASE_STABLE_RE" | sed 's/^v//' | awk -v a="$app_version" -v b="$repo_version" '
  function cmp(x, y,   i, p, q) { split(x, p, "."); split(y, q, "."); for (i = 1; i <= 3; i++) { if (p[i] + 0 != q[i] + 0) return (p[i] + 0 < q[i] + 0) ? -1 : 1 } return 0 }
  cmp($0, a) > 0 && cmp($0, b) <= 0 { n++ } END { print n + 0 }')"
[ "$missed" -lt 3 ] || echo "BEHIND: the copy misses $missed releases of the base. Read CHANGELOG.md and run scripts/sync-base.sh soon."

# ---- 1. the copy against its own manifest: was anything in base/ edited in the app? ----
echo
echo "Copy of the base against the version it was taken from"
edited=0
while read -r hash path; do
  if [ ! -f "$app/base/$path" ]; then bad MISSING "base/$path"; edited=$((edited + 1))
  elif [ "$(sha256sum < "$app/base/$path" | cut -d' ' -f1)" != "$hash" ]; then bad CHANGED "base/$path"; edited=$((edited + 1)); fi
done < "$app/base/MANIFEST"
while IFS= read -r -d '' f; do
  rel="${f#"$app/base/"}"
  case "$rel" in MANIFEST|src/*/bin/*|src/*/obj/*) continue ;; esac
  grep -qF "  $rel" "$app/base/MANIFEST" || { bad ADDED "base/$rel"; edited=$((edited + 1)); }
done < <(find "$app/base" -type f -print0)
[ "$edited" -gt 0 ] || note "unchanged ($(wc -l < "$app/base/MANIFEST") files)"

# ---- 2. the copy against this repository: what would sync-base.sh bring? ----
echo
echo "Copy of the base against $BASE_FROM"
tmp="$BASE_TMP/check"; mkdir -p "$tmp"
copy_base "$tmp"
behind="$(diff <(sort -k2 "$app/base/MANIFEST") <(sort -k2 "$tmp/base/MANIFEST") | grep '^[<>]' | awk '{print $3}' | sort -u)"
if [ -z "$behind" ]; then note "up to date"
else
  note "$(wc -l <<< "$behind") file(s) differ from base $repo_version (scripts/sync-base.sh brings them):"
  sed 's/^/    base\//' <<< "$behind" | head -40
  [ "$(wc -l <<< "$behind")" -le 40 ] || note "  ..."
fi

# ---- 3. rules that the files alone can show (docs/RULES.md) ----
echo
echo "Rules"
before=$problems
compose="$app/docker-compose.yml"
if [ -f "$compose" ]; then
  ! grep -nE '\$\{|\$[A-Za-z_]|env_file' "$compose" >/dev/null || bad OPS-02 "docker-compose.yml uses variables or an env file"
  ! grep -nE '^\s+(security_opt|cap_drop|cap_add|read_only|tmpfs|healthcheck|user|entrypoint|command):' "$compose" >/dev/null || bad OPS-02 "docker-compose.yml is not minimal: user, rights, health check and start command belong in the image"
  [ "$(grep -cE '^  [a-z0-9_-]+:$' <(sed -n '/^volumes:/,$p' "$compose"))" -le 2 ] || bad OPS-01 "docker-compose.yml has more than two volumes (data and db)"
  ! sed -n '/^  db:/,/^[a-z]/p' "$compose" | grep -qE '^\s+ports:' || bad OPS-01 "the database publishes a port: never, not for a test either"
  ! grep -qE '^\s+(BASE_DB|TZ):' "$compose" || note "hint OPS-02: since base 0.4.12 a NEW stack needs no BASE_DB and no TZ (the app finds the service db with the image defaults). An existing database keeps the user it was made with: keep BASE_DB there, TZ can go."
else bad OPS-01 "docker-compose.yml is missing"; fi
[ -z "$(find "$app" -name package.json -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' | head -1)" ] || bad CODE-06 "there is a package.json: the browser side has no build step"
while IFS= read -r -d '' f; do
  rel="${f#"$app/"}"
  ! grep -nE '<[^>]+ style=' "$f" >/dev/null || bad SEC-02 "$rel has an inline style attribute"
  ! grep -niE '<[^>]+ on[a-z]+=' "$f" >/dev/null || bad SEC-02 "$rel has an inline event handler"
  ! grep -nE '<script(>| [^>]*[^c]>)[^<]' "$f" >/dev/null || bad SEC-02 "$rel has an inline script"
  ! grep -nE '(src|href)="(https?:)?//' "$f" >/dev/null || bad SEC-02 "$rel loads something from another server"
done < <(find "$app/src" -path '*/wwwroot/*' -name '*.html' -not -path '*/bin/*' -not -path '*/obj/*' -print0 2>/dev/null)
while IFS= read -r -d '' f; do
  rel="${f#"$app/"}"
  ! grep -nE '\.innerHTML|insertAdjacentHTML|document\.write|\beval\(' "$f" >/dev/null || bad SEC-05 "$rel builds markup from text (use h() of base.js)"
done < <(find "$app/src" -path '*/wwwroot/*' -name '*.js' -not -path '*/bin/*' -not -path '*/obj/*' -print0 2>/dev/null)
while IFS= read -r -d '' de; do
  en="$(dirname "$de")/en.js"
  keys() { grep -oE "^\s*'[^']+':" "$1" | tr -d " ':" | sort; }
  if [ ! -f "$en" ]; then bad I18N-01 "${de#"$app/"} has no en.js next to it"
  elif ! diff <(keys "$de") <(keys "$en") >/dev/null; then bad I18N-01 "${de#"$app/"} and en.js do not have the same keys"; fi
done < <(find "$app/src" -path '*/wwwroot/i18n/de.js' -not -path '*/bin/*' -not -path '*/obj/*' -print0 2>/dev/null)
# CODE-05: the app's own code takes the time from a TimeProvider. Tests, bin/obj and the copy of the base (base/) are not looked at; comments are skipped,
# and a line that names CODE-05 is an exception written down on purpose.
app_code() { find "$app/src" -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -not -path '*Tests*' -print0 2>/dev/null; }
while IFS= read -r -d '' f; do
  hits="$(grep -nE '\bDateTime(Offset)?\.(Now|UtcNow|Today)\b' "$f" | grep -v 'CODE-05' | sed -E 's#//.*$##' | grep -E '\bDateTime(Offset)?\.(Now|UtcNow|Today)\b' | cut -d: -f1 | head -5 | paste -sd, -)"
  [ -z "$hits" ] || bad CODE-05 "${f#"$app/"}:$hits reads the system clock (DateTime.Now/UtcNow, DateTimeOffset.Now/UtcNow); take it from the TimeProvider"
done < <(app_code)
# I18N-02: every error code the app's server sends has a text in de and en (the app's i18n files or the base's): err.<code>, or a key of the app's own
# that ends in .<code> (a page that words some codes itself, as caddy's gate.denied.<code>). A code ending in a dot is built at run time and not checked.
codes="$(app_code | xargs -0 -r grep -ohE 'Error\.(Invalid|Conflict|Forbidden|NotFound|Unauthorized)\(\s*"[a-z0-9_.]+"|new( Error)?\(\s*ErrorKind\.[A-Za-z]+,\s*"[a-z0-9_.]+"' | grep -oE '"[a-z0-9_.]+"' | tr -d '"' | grep -v '\.$' | sort -u)"
if [ -n "$codes" ]; then
  for lang in de en; do
    keys="$( { find "$app/src" -path "*/wwwroot/i18n/$lang.js" -not -path '*/bin/*' -not -path '*/obj/*' -print0; printf '%s\0' "$app/base/ui/i18n/$lang.js"; } | xargs -0 -r cat 2>/dev/null | grep -oE "^\s*['\"][A-Za-z0-9_.-]+['\"]\s*:" | sed -E "s/^\s*['\"]//; s/['\"]\s*:$//" | sort -u)"
    missing=""
    for c in $codes; do grep -qxF "err.$c" <<< "$keys" || grep -qE "\.${c//./\\.}\$" <<< "$keys" || missing="$missing $c"; done
    [ -z "$missing" ] || bad I18N-02 "no text err.<code> in $lang.js for:$missing"
  done
fi
while IFS= read -r -d '' prog; do
  css="$(dirname "$prog")/wwwroot/app.css"
  [ -f "$css" ] || continue
  if grep -qE -e '--accent-color:' "$css"; then      # a colour, not a hue: AccentHue is its approximate hue and is not compared (COLOR-01); AccentColor (icon, theme colour) must be the same colour
    col_code="$(grep -oE 'AccentColor = "#[0-9A-Fa-f]{6}"' "$prog" | grep -oE '#[0-9A-Fa-f]{6}' | head -1 | tr 'A-F' 'a-f' || true)"
    col_css="$(grep -oE -e '--accent-color: *#[0-9A-Fa-f]{6}' "$css" | grep -oE '#[0-9A-Fa-f]{6}' | head -1 | tr 'A-F' 'a-f' || true)"
    [ -z "$col_css" ] || [ "$col_code" = "$col_css" ] || bad CONTRACT-02 "${prog#"$app/"}: AccentColor (${col_code:-none}) is not the --accent-color of app.css ($col_css); the icon and the theme colour come from it"
    continue
  fi
  hue_code="$(grep -oE 'AccentHue = [0-9]+' "$prog" | grep -oE '[0-9]+' | head -1 || true)"
  hue_css="$(grep -oE -e '--accent-hue: [0-9]+' "$css" | grep -oE '[0-9]+' | head -1 || true)"
  [ -n "$hue_code" ] && [ "$hue_code" = "$hue_css" ] || bad CONTRACT-02 "${prog#"$app/"}: AccentHue ($hue_code) is not the --accent-hue of app.css ($hue_css)"
done < <(find "$app/src" -maxdepth 2 -name Program.cs -not -path '*/bin/*' -not -path '*/obj/*' -print0 2>/dev/null)
# OPS-04: the app's image (the Dockerfile at its root) checks its own health; since 0.4.7 with bash over /dev/tcp, not by starting a runtime every 30 seconds
df="$app/Dockerfile"
if [ -f "$df" ]; then
  if ! grep -qE '^HEALTHCHECK ' "$df"; then bad OPS-04 "Dockerfile has no HEALTHCHECK (the container asks /api/health)"
  elif grep -qE '^HEALTHCHECK .*"dotnet"' "$df"; then note "hint: the Dockerfile starts dotnet for its health check; the start app's asks with bash (0.4.7, much less CPU when idle)"; fi
fi
if [ -f "$app/CLAUDE.md" ]; then
  grep -q "base version: \*\*$app_version\*\*" "$app/CLAUDE.md" || bad CODE-07 "CLAUDE.md does not name the base version $app_version of the copy"
else bad CODE-07 "CLAUDE.md is missing"; fi
# DOC-01 to DOC-04: the README is the product page. It has an Install part, no headings of a work log, and its links point to files that exist;
# a missing picture and a README longer than 150 lines are said as hints.
readme="$app/README.md"
if [ -f "$readme" ]; then
  grep -qiE '^##+ +install' "$readme" || bad DOC-02 "README.md has no Install part (## Install)"
  log_heads="$(grep -iE '^#+ +(state|status|stand|plan|plans|roadmap|phases?|structure|folder structure|struktur|aufbau|map|decisions|entscheidungen|notes|notizen|todo|open questions|offene fragen)\b' "$readme" | head -3 | paste -sd'|' -)"
  [ -z "$log_heads" ] || bad DOC-03 "README.md has headings of a work log ($log_heads): move them to docs/"
  broken=""
  while IFS= read -r link; do
    path="${link%%#*}"
    [ -z "$path" ] || [ -e "$app/$path" ] || broken="$broken $path"
  done < <(grep -oE '\]\([^)[:space:]]+\)' "$readme" | sed -E 's/^\]\(//; s/\)$//' | grep -vE '^(https?:|mailto:|#)')
  [ -z "$broken" ] || bad DOC-02 "README.md links to files that do not exist:$broken"
  grep -qE '!\[[^]]*\]\(|<img ' "$readme" || note "hint DOC-04: README.md has no screenshot yet (docs/screenshots/, made-up data)"
  [ "$(wc -l < "$readme")" -le 150 ] || note "hint DOC-04: README.md has $(wc -l < "$readme") lines; move the long parts into docs/"
else bad DOC-01 "README.md is missing"; fi
[ "$problems" -gt "$before" ] || note "nothing found by the file checks (the tests of the base cover the rest)"

echo
if [ "$problems" -eq 0 ]; then echo "Clean."; exit 0; fi
echo "$problems finding(s)."
exit 1
