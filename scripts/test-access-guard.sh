#!/usr/bin/env bash
# Proves tools/access-guard.py (AUTH-14): SQL that asks a person for state = 'active' alone is found, both halves and other tables are not,
# the allow list lets a line through and only shrinks, and the base itself is clean. No build, no Docker: a few seconds.
#
#   scripts/test-access-guard.sh
#
# Last line: "access guard: green" or "access guard: red (what failed)".
set -uo pipefail
src="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
failed=()
check() { local name="$1"; shift; if "$@"; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name"; failed+=("$name"); fi; }
app="$tmp/app"; mkdir -p "$app/src/App/Data" "$app/scripts"
run() { python3 "$src/tools/access-guard.py" "$app" > "$tmp/out" 2>&1; echo $? > "$tmp/code"; }
code() { [ "$(cat "$tmp/code")" = "$1" ]; }
found() { grep -qF -- "$1:$2 " "$tmp/out"; }

cat > "$app/src/App/Data/Bad.cs" <<'CS'
class Bad
{
    const string Plain = "select 1 from users where id = $1 and state = 'active'";
    const string Joined = """
        select 1 from mail m
          join users u on u.id = m.owner_id and u.state = 'active'
        """;
    const string Parts = "select 1 from users p where p.id = $1 " +
        "and p.state = 'active'";
    const string Fragment = "u.state = 'active'";
    string Holes(string x) => $"select {string.Join(",", x)} from files f, users o where o.state = '{PersonState.Active}'";
    const string OneOfTwo = "select 1 from users a join users b on b.id <> a.id where a.state = 'active' and a.hub_ended_at is null and b.state = 'active'";
}
CS
printf "create view v as\n  select id from users where state = 'active';\n" > "$app/src/App/Data/001_view.sql"
cat > "$app/src/App/Data/Good.cs" <<'CS'
class Good
{
    // where state = 'active' from users: a comment
    const string Both = "select 1 from users u where u.state = 'active' and u.hub_ended_at is null";
    const string Split = "select 1 from users where state = 'active' " +
        "and hub_ended_at is null";
    const string Helper = $"select 1 from users u where {PersonAccess.Holds("u")}";
    const string Write = "update users set name = $2, state = 'active' where id = $1";
    const string Other = "select 1 from jobs j where j.state = 'active'";
    const string Beside = "select 1 from jobs j join users u on u.id = j.user_id where j.state = 'active' and u.hub_ended_at is null";
}
CS
run
check "a plain statement is found" found src/App/Data/Bad.cs 3
check "a raw string over lines is found" found src/App/Data/Bad.cs 6
check "a statement joined by + is found" found src/App/Data/Bad.cs 9
check "a shared fragment on u is found" found src/App/Data/Bad.cs 10
check "a statement with holes is found" found src/App/Data/Bad.cs 11
check "the second person without its half is found" found src/App/Data/Bad.cs 12
check "a .sql file is found" found src/App/Data/001_view.sql 2
check "nothing else is found" test "$(wc -l < "$tmp/out")" -eq 7
check "exit code 1" code 1

echo "the allow list"
rm "$app/src/App/Data/Bad.cs"
printf '# why\nsrc/App/Data/001_view.sql\twhere state\n' > "$app/scripts/access-allow.txt"
run
check "an allowed line passes" code 0
rm "$app/src/App/Data/001_view.sql"
run
check "a line that is found no more is a finding" grep -q "no longer found" "$tmp/out"

echo "the base itself"
check "is clean with its own list" python3 "$src/tools/access-guard.py" "$src"

if [ ${#failed[@]} -eq 0 ]; then echo "access guard: green"; exit 0; fi
echo "access guard: red (${failed[*]})"; exit 1
