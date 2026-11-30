#!/usr/bin/env bash
# Makes qr-fixtures.json: the modules of QR codes as ui/qr.js itself draws them, by running that script in the machine's Chromium (a headless browser reads a
# small page that imports the module and prints the rows). The C# port (Base.Ui/Qr.cs) is tested against this file, never against itself (TEST-01).
# Run it again only when ui/qr.js changes. Needs: chromium, python3.   Usage: tests/Base.Tests/TestData/make-qr-fixtures.sh
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
chrome="${WALK_CHROME:-$(command -v chromium || command -v chromium-browser || command -v google-chrome)}"
work="$(mktemp -d)"
server=""
cleanup() { [ -n "$server" ] && kill "$server" 2>/dev/null; rm -rf "$work"; }
trap cleanup EXIT

cp "$root/ui/qr.js" "$work/qr.js"
cp "$here/qr-fixtures.html" "$work/index.html"
port=$(( (RANDOM % 20000) + 20000 ))
(cd "$work" && python3 -m http.server "$port" --bind 127.0.0.1 >/dev/null 2>&1) &
server=$!
sleep 1
# the page writes its answer into <pre id="out">; --dump-dom prints the page after the module ran
profile="$(mktemp -d)"
"$chrome" --headless=new --no-sandbox --disable-gpu --user-data-dir="$profile" --virtual-time-budget=10000 --dump-dom "http://127.0.0.1:$port/" > "$work/dom.html" 2>/dev/null
rm -rf "$profile"
python3 -I - "$work/dom.html" "$here/qr-fixtures.json" <<'PY'
import html, json, re, sys
dom = open(sys.argv[1], encoding='utf-8').read()
m = re.search(r'<pre id="out">(.*?)</pre>', dom, re.S)
if not m or not m.group(1).strip():
    sys.exit('the page printed nothing: ' + dom[:300])
data = json.loads(html.unescape(m.group(1)))
assert len(data) >= 3 and all(len(c['rows']) == len(c['rows'][0]) for c in data)
json.dump(data, open(sys.argv[2], 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('wrote', sys.argv[2], [(len(c['text']), len(c['rows'])) for c in data])
PY
