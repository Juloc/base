#!/usr/bin/env bash
# tools/check-gh.sh against a stub `gh` and a throwaway remote: which run it takes and what it says (decision 1136). Nothing leaves this machine.
#   scripts/test-check-gh.sh
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/bin"
cat >"$tmp/bin/gh" <<'STUB'
#!/usr/bin/env bash
# STUB_PUSH: id of the run a push started ("" none), of the workflow 7, the file server.yml (GitHub calls it what the default branch says); STUB_DISPATCH=fail: no workflow to start; STUB_CONCLUSION
case "$1 $2" in
  "auth status") ;;
  "repo view") case "$*" in *visibility*) echo PUBLIC ;; *nameWithOwner*) echo example/app ;; *) echo app ;; esac ;;
  "workflow run") [ "${STUB_DISPATCH:-ok}" = ok ] || { echo "no workflow" >&2; exit 1; }; : >"$STUB_MARK" ;;
  "run list") case "$*" in *"--event push"*) [ -z "${STUB_PUSH:-}" ] || echo "$STUB_PUSH 7" ;; *) [ ! -f "$STUB_MARK" ] || echo 22 ;; esac ;;
  "run view") case "$*" in *url*) echo "https://example.com/runs/$3" ;; *log-failed*) echo "error: it broke" ;; esac ;;
  "api repos/{owner}/{repo}/actions/workflows/7") echo .github/workflows/server.yml ;;
  "api -i") printf 'HTTP/2.0 200 OK\n\n{"status": "completed", "conclusion": "%s"}\n' "${STUB_CONCLUSION:-success}" ;;
esac
STUB
chmod +x "$tmp/bin/gh"
fail=0
run() { # run <name> <expected exit> <expected text> <started: yes|no> then VAR=value ...
  local name="$1" want="$2" line="$3" started="$4" d="$tmp/$1" out got was=no; shift 4
  git init -q --bare "$d.remote"; git init -q -b work "$d"
  mkdir -p "$d/.github/workflows"
  printf 'name: %s\non:\n  push:\n  pull_request:\n' "${FLOW_NAME:-build}" >"$d/.github/workflows/server.yml"
  git -C "$d" add -A; git -C "$d" -c user.name=t -c user.email=t@example.com commit -qm one; git -C "$d" remote add origin "$d.remote"
  out="$(cd "$d" && env PATH="$tmp/bin:$PATH" XDG_CACHE_HOME="$tmp/cache" STUB_MARK="$d.started" CHECK_GH_EVERY_S=0 CHECK_GH_FIND_EVERY_S=0 CHECK_GH_PUSH_S=0 CHECK_GH_START_S=0 "$@" "$root/tools/check-gh.sh" 2>&1)"
  got=$?; [ ! -f "$d.started" ] || was=yes
  if [ "$got" = "$want" ] && [ "$was" = "$started" ] && grep -qF "$line" <<<"$out"; then echo "ok   $name"; else echo "FAIL $name (exit $got, started $was)"; echo "$out"; fail=1; fi
}
run push-green 0 "check: green (GitHub run https://example.com/runs/11)" no STUB_PUSH=11
run push-red 1 "check: red (GitHub run https://example.com/runs/11)" no STUB_PUSH=11 STUB_CONCLUSION=failure
run no-push-run-starts-one 0 "check: green (GitHub run https://example.com/runs/22)" yes
FLOW_NAME=Server run push-of-another-workflow 0 "check: green (GitHub run https://example.com/runs/22)" yes STUB_PUSH=11
run nothing 2 "check: could not run" no STUB_DISPATCH=fail
exit $fail
