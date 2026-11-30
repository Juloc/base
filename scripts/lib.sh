#!/usr/bin/env bash
# Shared by new-app.sh, sync-base.sh and check-app.sh: what "the base inside an app" is.
#
# An app carries a COPY of the base in its folder base/ (CODE-07):
#   base/src/Base.*   the C# modules, referenced by the app's project
#   base/ui/          the look (only while a module still embeds files of it; the 1.0 modules carry their own: Base.Ui/Theme)
#   base/RULES.md     the rulebook of this version
#   base/LESSONS.md   what went wrong before, so it happens once (DOC-06)
#   base/GUIDE.md     how to build a page, a service, a component, the texts (the guide of the base)
#   base/tools/       what an app runs on itself: check.sh before a push (TEST-03), the walkthrough (TEST-04)
#   base/VERSION      the version of the base the copy was taken from
#   base/MANIFEST     SHA-256 of every file of the copy, so drift can be shown
# Nothing in base/ is edited in the app. A change goes into the base repository and comes back with sync-base.sh.

BASE_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# The modules of the two layouts: 0.x (a JSON door, one page with a script) and 1.0 (server pages from C# components). Which one a copy has is told by
# its folder src/Base.Ui (layout_of_source, layout_of_app); the version number is not used for it, so a tree that is still on its way to 1.0 is told right too.
BASE_MODULES_0X="Base.Core Base.Data Base.Accounts Base.Web"
BASE_MODULES_10="Base.Core Base.Data Base.Service Base.Accounts Base.Ui Base.Web"
BASE_MODULES="$BASE_MODULES_10"

# ---- the start app and the four calls: THE one place that names them (the chief changes these lines when the start app is renamed) ----
# START_APP_DIR     the 1.0 start project inside the base repository; new-app.sh copies it
# START_APP_NAME    its namespace, project and assembly name; also the stem of its host class (<name>Host, <name>Program) and of its test names
# START_APP_ID      its app id (lower case, in strings: the migration set, the cookie)
# START_APP_TITLE   the name people see, as written in its BaseAppOptions
# BASE_CALL_*       the four calls an app makes (check-app.sh looks for them; migrate-1.0.sh writes them into its report)
START_APP_DIR="samples/Skeleton"
START_APP_NAME="Skeleton"
START_APP_ID="skeleton"
START_APP_TITLE="Skeleton"
BASE_CALL_ADD="AddBasePages"; BASE_CALL_START="StartBasePagesAsync"; BASE_CALL_USE="UseBasePages"; BASE_CALL_MAP="MapBasePages"

# ---- the rules of 1.0 that wait for the owner's decision (D6: PAGE-01, PAGE-02, SVC-01, PERF-01 to PERF-04) ----
# One switch. Off (0) by default: a check that enforces a NEW rule only prints a hint. BASE_NEW_RULES=1 turns them all into findings (check-app.sh)
# and the budget step of tools/check.sh (which holds its own copy of this default: an app's check.sh does not source this file) into a gate.
BASE_NEW_RULES="${BASE_NEW_RULES:-0}"
new_rules() { [ "$BASE_NEW_RULES" = 1 ]; }

fail() { echo "error: $*" >&2; exit 1; }

# Where the copied files come from (BASE_SRC). By default the newest STABLE release (a tag vX.Y.Z, no suffix) inside the major version
# of the app, so an app of 0.x is never pulled into 1.0 by a sync (a deliberate step: --major). Unpacked from git:
# an app never gets what is still being built on main. use_source head takes this working tree as it is (to try out what is not released).
#
#   use_source <release|head> [<major>|any] [pre]
#
# major: the first number of the app's base/VERSION, or "any" (new-app.sh has no app yet: the highest major). pre: pre-release tags
# (vX.Y.Z-something) are candidates too. Order: v0.10.0 above v0.9.0, and v1.0.0 above v1.0.0-dev.2 (versionsort.suffix=-).
# Sets BASE_NEWER_MAJOR to the newest stable tag of a higher major than the one used (empty when there is none).
BASE_TMP="$(mktemp -d)"; trap 'rm -rf "$BASE_TMP"' EXIT
BASE_SRC="$BASE_ROOT"; BASE_FROM="this working tree"; BASE_NEWER_MAJOR=""
BASE_STABLE_RE='^v[0-9]+\.[0-9]+\.[0-9]+$'
base_tags() { git -C "$BASE_ROOT" -c versionsort.suffix=- tag -l 'v[0-9]*' --sort=-v:refname; }
use_source() {
  local mode="${1:-release}" major="${2:-any}" pre="${3:-}" tag re="$BASE_STABLE_RE" tags
  [ "$mode" != head ] || return 0
  [ "$pre" != pre ] || re='^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'
  tags="$(base_tags | grep -E "$re" || true)"
  [ "$major" = any ] || tags="$(grep -E "^v$major\." <<< "$tags" || true)"
  tag="$(head -1 <<< "$tags")"
  if [ -z "$tag" ]; then
    [ "$major" = any ] && fail "no release tag (vX.Y.Z) in $BASE_ROOT; --head takes the working tree instead"
    fail "no stable release tag of major $major (v$major.Y.Z) in $BASE_ROOT; --pre also takes pre-releases, --head the working tree"
  fi
  if [ "$major" != any ]; then
    local top; top="$(base_tags | grep -E "$BASE_STABLE_RE" | head -1)"
    [ -z "$top" ] || [ "$(base_major "$top")" -le "$major" ] || BASE_NEWER_MAJOR="$top"
  fi
  mkdir -p "$BASE_TMP/release"
  git -C "$BASE_ROOT" archive "$tag" | tar -x -C "$BASE_TMP/release"
  BASE_SRC="$BASE_TMP/release"; BASE_FROM="release $tag"
}
# base_major <version or tag>: the first number (v1.2.3 and 1.2.3 give 1)
base_major() { local v="${1#v}"; echo "${v%%.*}"; }
# major_hint: one line when a newer major exists than the one used
major_hint() { [ -z "$BASE_NEWER_MAJOR" ] || echo "note: a newer major exists ($BASE_NEWER_MAJOR). This stays inside the app's major. An app of 0.x moves with scripts/migrate-1.0.sh (it rewrites the app); sync-base.sh <app> --major renews the copy of an app that is already on the layout of the newer major."; }

# layout_of_source: 1 when BASE_SRC is a base of 1.0 (server pages: it has src/Base.Ui), else 0. layout_of_app <app>: the same for the copy in <app>/base.
layout_of_source() { if [ -d "$BASE_SRC/src/Base.Ui" ]; then echo 1; else echo 0; fi; }
layout_of_app() { if [ -d "$1/base/src/Base.Ui" ]; then echo 1; else echo 0; fi; }

# copy_base <app folder>: writes <app>/base fresh from BASE_SRC. The modules and the files follow the layout of the source: a 1.0 source brings
# Base.Service and Base.Ui and no top-level ui/ (the look lives in Base.Ui/Theme); ui/ is copied only while a module of the source still embeds files from it.
copy_base() {
  local dest="$1/base" m modules="$BASE_MODULES_0X"
  [ "$(layout_of_source)" -eq 0 ] || modules="$BASE_MODULES_10"
  rm -rf "$dest"
  mkdir -p "$dest/src"
  for m in $modules; do
    mkdir -p "$dest/src/$m"
    (cd "$BASE_SRC/src/$m" && find . -type f -not -path './bin/*' -not -path './obj/*' -print0 | xargs -0 -I{} cp --parents {} "$dest/src/$m/")
  done
  if [ -d "$BASE_SRC/ui" ] && { [ "$(layout_of_source)" -eq 0 ] || grep -qsE '\.\.[\\/]\.\.[\\/]ui[\\/]' "$dest"/src/*/*.csproj; }; then cp -r "$BASE_SRC/ui" "$dest/ui"; fi
  [ ! -d "$BASE_SRC/tools" ] || cp -r "$BASE_SRC/tools" "$dest/tools"
  cp "$BASE_SRC/VERSION" "$dest/VERSION"
  cp "$BASE_SRC/docs/RULES.md" "$dest/RULES.md"
  [ ! -f "$BASE_SRC/docs/LESSONS.md" ] || cp "$BASE_SRC/docs/LESSONS.md" "$dest/LESSONS.md"
  [ ! -f "$BASE_SRC/docs/GUIDE.md" ] || cp "$BASE_SRC/docs/GUIDE.md" "$dest/GUIDE.md"
  cp "$BASE_SRC/templates/app/base-README.md" "$dest/README.md"
  write_manifest "$dest"
}

# write_manifest <base folder>: one line per file, "hash  path", sorted by path
write_manifest() {
  (cd "$1" && find . -type f -not -name MANIFEST -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sed 's#  \./#  #') > "$1/MANIFEST"
}
