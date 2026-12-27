#!/usr/bin/env bash
# Tests of the shards of check.sh (decision 983): how tools/shard.sh deals out the classes and what tools/shard-proof.sh refuses. No build, no tests run.
set -uo pipefail
src="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
fails=0
ok() { local name="$1"; shift; if "$@" >"$tmp/out" 2>&1; then echo "ok   $name"; else echo "FAIL $name"; tail -n 5 "$tmp/out"; fails=1; fi; }
no() { local name="$1"; shift; if "$@" >"$tmp/out" 2>&1; then echo "FAIL $name (was green)"; fails=1; else echo "ok   $name"; fi; }

# three shards of five classes, as shard_plan writes them
make() {
  rm -rf "$tmp/r"
  local i
  for i in 1 2 3; do
    mkdir -p "$tmp/r/shard-$i"
    printf 'p\tA\np\tB\np\tC\np\tD\np\tE\n' >"$tmp/r/shard-$i/classes.all"
    awk -v i="$i" '(NR - 1) % 3 == i - 1' "$tmp/r/shard-$i/classes.all" >"$tmp/r/shard-$i/classes.ran"
    echo "$i/3" >"$tmp/r/shard-$i/shard"; echo 12 >"$tmp/r/shard-$i/listed"; echo 4 >"$tmp/r/shard-$i/total"; echo 0 >"$tmp/r/shard-$i/skipped"
  done
}
proof() { "$src/tools/shard-proof.sh" "$tmp/r"; }
make; ok "every class once and every test run" proof
make; echo 3 >"$tmp/r/shard-2/total"; no "a test that did not run" proof
make; echo 5 >"$tmp/r/shard-2/total"; ok "a theory that runs more rows than are listed" proof
make; : >"$tmp/r/shard-3/classes.ran"; no "a class in no shard" proof
make; printf 'p\tA\n' >>"$tmp/r/shard-2/classes.ran"; no "a class in two shards" proof
make; rm -rf "$tmp/r/shard-2"; no "a shard that is missing" proof
make; echo 1/3 >"$tmp/r/shard-2/shard"; no "a shard twice" proof
make; echo 'p	F' >>"$tmp/r/shard-2/classes.all"; no "different lists" proof
make; rm "$tmp/r/shard-1/total"; no "a shard with no result" proof

# the summaries of the test runs, with the colour codes of a runner
. "$src/tools/shard.sh"
CHECK_SHARD_OUT="$tmp/c"; mkdir -p "$CHECK_SHARD_OUT"
printf '\033[32m  total: 7\n  skipped: 1\n\033[m  total: 5\n  skipped: 0\n' >"$tmp/log"
shard_count "$tmp/log"
ok "the totals of all summaries are summed" test "$(cat "$tmp/c/total") $(cat "$tmp/c/skipped")" = "12 1"
printf 'p\tA\nq\tB\n' >"$tmp/c/classes.ran"
filter_q() { shard_filter_for q && [ "${shard_filter[*]}" = "--filter-class B" ]; }
ok "a project gets its own classes" filter_q
no "a project with no class in the shard" shard_filter_for r

# the listing of the runner ends with a colour reset on its own line: it is no test
dotnet() { printf 'N.A\r\nN.B\n\033[0m\n'; }
ok "a colour reset in the listing is not counted" test "$(shard_list x.dll tests | grep -c .)" = 2
unset -f dotnet

[ "$fails" -eq 0 ] || { echo "test-shard: red"; exit 1; }
echo "test-shard: green"
