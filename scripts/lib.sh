#!/usr/bin/env bash
# Shared by new-app.sh, sync-base.sh and check-app.sh: what "the base inside an app" is.
#
# An app carries a COPY of the base in its folder base/ (CODE-07):
#   base/src/Base.*   the C# modules, referenced by the app's project
#   base/ui/          the look, embedded by Base.Web and served under /base/
#   base/RULES.md     the rulebook of this version
#   base/LESSONS.md   what went wrong before, so it happens once (DOC-06)
#   base/tools/       what an app runs on itself: check.sh before a push (TEST-03), the walkthrough (TEST-04)
#   base/VERSION      the version of the base the copy was taken from
#   base/MANIFEST     SHA-256 of every file of the copy, so drift can be shown
# Nothing in base/ is edited in the app. A change goes into the base repository and comes back with sync-base.sh.

BASE_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BASE_MODULES="Base.Core Base.Data Base.Accounts Base.Web"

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
major_hint() { [ -z "$BASE_NEWER_MAJOR" ] || echo "note: a newer major exists ($BASE_NEWER_MAJOR). This stays inside the app's major; sync-base.sh <app> --major moves to it on purpose."; }

# copy_base <app folder>: writes <app>/base fresh from BASE_SRC
copy_base() {
  local app="$1" dest="$1/base" m
  rm -rf "$dest"
  mkdir -p "$dest/src"
  for m in $BASE_MODULES; do
    mkdir -p "$dest/src/$m"
    (cd "$BASE_SRC/src/$m" && find . -type f -not -path './bin/*' -not -path './obj/*' -print0 | xargs -0 -I{} cp --parents {} "$dest/src/$m/")
  done
  cp -r "$BASE_SRC/ui" "$dest/ui"
  [ ! -d "$BASE_SRC/tools" ] || cp -r "$BASE_SRC/tools" "$dest/tools"
  cp "$BASE_SRC/VERSION" "$dest/VERSION"
  cp "$BASE_SRC/docs/RULES.md" "$dest/RULES.md"
  [ ! -f "$BASE_SRC/docs/LESSONS.md" ] || cp "$BASE_SRC/docs/LESSONS.md" "$dest/LESSONS.md"
  cp "$BASE_SRC/templates/app/base-README.md" "$dest/README.md"
  write_manifest "$dest"
}

# write_manifest <base folder>: one line per file, "hash  path", sorted by path
write_manifest() {
  (cd "$1" && find . -type f -not -name MANIFEST -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sed 's#  \./#  #') > "$1/MANIFEST"
}
