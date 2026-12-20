#!/usr/bin/env bash
# Proves, without the network, that name-clash.sh finds an app's type of the same name as a new public type of the base: a throwaway git repo with a tag and a
# later commit that adds public sealed class ItemHead, public record FooSpec<T> and an internal class; a stub instead of gh code search (NAME_CLASH_SEARCH_CMD).
#
#   scripts/test-name-clash.sh
#
# Last line: "name clash test: green" or "name clash test: red (what failed)"; the exit code says the same.
set -uo pipefail
src="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
failed=()
check() { local name="$1"; shift; if "$@"; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name"; failed+=("$name"); fi; }
has() { grep -qF -- "$1" <<< "$2"; }
G=(-c user.name=test -c user.email=test@example.com -c commit.gpgsign=false -c tag.gpgsign=false)
g() { git "${G[@]}" "$@"; }

repo="$tmp/base"; mkdir -p "$repo/scripts" "$repo/src/Base.Ui"
cp "$src/scripts/name-clash.sh" "$repo/scripts/"
printf 'namespace Base.Ui;\npublic sealed class Old { }\n' > "$repo/src/Base.Ui/Old.cs"
g -C "$repo" init -q -b main; g -C "$repo" add -A; g -C "$repo" commit -q -m old; g -C "$repo" tag v1.0.0
printf 'namespace Base.Ui;\npublic sealed class ItemHead { }\npublic record FooSpec<T>(T Value);\ninternal class Hidden { }\n' > "$repo/src/Base.Ui/New.cs"
# a working-tree file that is not committed must not count
printf 'public class Stray { }\n' > "$repo/src/Base.Ui/Stray.cs"
g -C "$repo" add src/Base.Ui/New.cs; g -C "$repo" commit -q -m new
N="$repo/scripts/name-clash.sh"
printf '# apps\nowner/base\nowner/todo notrailer\nowner/finance\n' > "$tmp/apps.txt"

cat > "$tmp/search.sh" <<'S'
#!/usr/bin/env bash
echo "$1" >> "$NC_CALLS"
m() { printf '{"repository":{"nameWithOwner":"%s"},"path":"%s","textMatches":[{"fragment":"%s"}]}' "$1" "$2" "$3"; }
case "$1" in
  ItemHead) echo "[$(m owner/todo src/Todo/Components/ItemHead.cs 'public sealed class ItemHead : IComponent'),$(m owner/finance base/src/Base.Ui/ItemHead.cs 'public sealed class ItemHead'),$(m owner/stranger src/ItemHead.cs 'class ItemHead'),$(m owner/finance src/Use.cs '<ItemHead Title=\"x\" />'),$(m owner/base src/Base.Ui/ItemHead.cs 'class ItemHead')]" ;;
  *) echo "[]" ;;
esac
S
chmod +x "$tmp/search.sh"
export NAME_CLASH_SEARCH_CMD="$tmp/search.sh" NAME_CLASH_PAUSE=0 NC_CALLS="$tmp/calls"

echo "a clash"
out="$("$N" --list "$tmp/apps.txt" 2>&1)"; rc=$?
check "exit 1" test "$rc" -eq 1
check "the one clash is named with repo and path" has "ItemHead: owner/todo src/Todo/Components/ItemHead.cs" "$out"
check "exactly one clash line" test "$(grep -c '^[A-Za-z]*: owner/' <<< "$out")" -eq 1
check "last line counts one clash" test "$(tail -n1 <<< "$out")" = "name clash: 1 (ItemHead)"
check "searched the two new public names only (generics stripped, internal and uncommitted ignored)" test "$(sort "$tmp/calls" | tr '\n' ' ')" = "FooSpec ItemHead "

echo "no new names"
: > "$tmp/calls"
out="$("$N" HEAD --list "$tmp/apps.txt" 2>&1)"; rc=$?
check "exit 0, none (0 new names)" bash -c '[ "$1" -eq 0 ] && [ "$2" = "name clash: none (0 new names)" ]' _ "$rc" "$out"
check "no search at all" test ! -s "$tmp/calls"

echo "cannot run"
"$N" --list "$tmp/missing.txt" >/dev/null 2>&1; check "no list: exit 2" test "$?" -eq 2
"$N" nosuchref --list "$tmp/apps.txt" >/dev/null 2>&1; check "unknown ref: exit 2" test "$?" -eq 2

if [ "${#failed[@]}" -eq 0 ]; then echo "name clash test: green"; exit 0; fi
echo "name clash test: red ($(IFS=';'; echo "${failed[*]}"))"; exit 1
