#!/usr/bin/env bash
# Proves the layout warnings of check-app.sh (SVC-01, decision 330 D): a made-up app with each layout fault gets a warning that names the file and the rule,
# the app is NOT failed (exit code 0), and a fresh app (the start app's layout) gets none. No build, no Docker: a few seconds.
#
#   scripts/test-check-layout.sh
#
# Last line: "layout check: green" or "layout check: red (what failed)". With base 1.2 the warnings become findings and this test changes with them.
set -uo pipefail
src="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
failed=()
check() { local name="$1"; shift; if "$@"; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name"; failed+=("$name"); fi; }
app="$tmp/lay-app"
"$src/scripts/new-app.sh" lay-app "$app" --head >/dev/null 2>&1 || { echo "layout check: red (new-app.sh failed)"; exit 1; }
run() { "$src/scripts/check-app.sh" "$app" --head > "$tmp/out" 2>&1; echo $? > "$tmp/code"; }
has() { grep -qE -- "$1" "$tmp/out"; }

echo "a fresh app"
run
check "has no layout warning" bash -c '! grep -q "WARN" "$1"' _ "$tmp/out"
check "exit code 0" grep -qx 0 "$tmp/code"

echo "an app with each fault"
p="$app/src/LayApp"
mkdir -p "$p/Stuff" "$p/Workers" "$p/Integrations"
echo "// x" > "$p/Stuff/A.cs"
for i in 1 2 3 4 5 6 7 8 9; do echo "namespace LayApp; public sealed class P$i {}" > "$p/Pages/P$i.cs"; done
rm -rf "$p/Pages/Items"
echo "namespace LayApp; public sealed class Caller { System.Net.Http.HttpClient C = new(); }" > "$p/Service/Caller.cs"
echo "namespace LayApp; public sealed class Job : Microsoft.Extensions.Hosting.BackgroundService { protected override System.Threading.Tasks.Task ExecuteAsync(System.Threading.CancellationToken t) => System.Threading.Tasks.Task.CompletedTask; }" > "$p/Service/Job.cs"
# the right places are not warned about
echo "namespace LayApp; public sealed class Ok { System.Net.Http.HttpClient C = new(); }" > "$p/Integrations/Ok.cs"
echo "namespace LayApp; public sealed class OkJob : Microsoft.Extensions.Hosting.BackgroundService { protected override System.Threading.Tasks.Task ExecuteAsync(System.Threading.CancellationToken t) => System.Threading.Tasks.Task.CompletedTask; }" > "$p/Workers/OkJob.cs"
run
check "an unknown top folder is named" has 'WARN SVC-01 .*LayApp/Stuff/ is not a layer folder'
check "a layer with too many files and no topic folder is named" has 'WARN SVC-01 .*LayApp/Pages/ holds 9 files'
check "an HTTP client outside Integrations/ is named with its file" has 'WARN SVC-01 .*Service/Caller\.cs uses an HTTP client'
check "a background job outside Workers/ is named with its file" has 'WARN SVC-01 .*Service/Job\.cs is a background job'
check "Integrations/ and Workers/ are not warned about" bash -c '! grep -E "Integrations/Ok|Workers/OkJob" "$1" | grep -q WARN' _ "$tmp/out"
check "the warnings say they become findings with base 1.2" has 'base 1\.2'
check "the app is not failed (exit code 0)" grep -qx 0 "$tmp/code"

echo "a hard rule still fails"
printf 'namespace LayApp; public sealed class Bad { string S = "select 1"; }\n' > "$p/Pages/Bad.cs"
run
check "SQL in Pages/ is a finding and exits 1" bash -c 'grep -q "PAGE-02" "$1" && grep -qx 1 "$2"' _ "$tmp/out" "$tmp/code"

echo "a text the base has too (I18N-01)"
printf '\nerr.failed = own\n' | tee -a "$p/Texts/de.txt" >> "$p/Texts/en.txt"
w="$(bash -c 'source "$1/scripts/lib.sh"; warn_text_clashes "$2"' _ "$src" "$app" 2>&1)"
check "the warning names the key and both files" bash -c 'grep -q "warning: I18N-01.*err.failed.*Texts/de.txt.*base/src/Base.Ui/Texts/de.txt" <<< "$1"' _ "$w"
run
check "check-app.sh names it as a finding" has "I18N-01 .*err\.failed"
printf '\n' >> "$p/Texts/de.txt"
sed -i 's/^err\.failed = own$/#! override\nerr.failed = own/' "$p/Texts/de.txt" "$p/Texts/en.txt"
check "'#! override' silences the warning" bash -c '[ -z "$(source "$1/scripts/lib.sh"; text_clashes "$2")" ]' _ "$src" "$app"

echo
if [ ${#failed[@]} -eq 0 ]; then echo "layout check: green"; else echo "layout check: red (${failed[*]})"; exit 1; fi
