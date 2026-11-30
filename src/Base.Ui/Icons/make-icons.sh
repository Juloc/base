#!/usr/bin/env bash
# Makes icons.svg, the one icon file of the server pages (KIT-01): a <symbol> per icon and pack, drawn by ui/icons.js itself in the machine's Chromium, so the
# server never has a second copy of a drawing that could drift (TEST-01: the proof is the original, not a port). The file names the hash of ui/icons.js it was
# made from; a test fails when icons.js changes without this script being run again.
# Run it again only when ui/icons.js changes. Needs: chromium, python3.   Usage: src/Base.Ui/Icons/make-icons.sh
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
chrome="${WALK_CHROME:-$(command -v chromium || command -v chromium-browser || command -v google-chrome)}"
work="$(mktemp -d)"
server=""
cleanup() { [ -n "$server" ] && kill "$server" 2>/dev/null; rm -rf "$work"; }
trap cleanup EXIT

cp "$root/ui/icons.js" "$work/icons.js"
cp "$here/make-icons.html" "$work/index.html"
port=$(( (RANDOM % 20000) + 20000 ))
(cd "$work" && python3 -m http.server "$port" --bind 127.0.0.1 >/dev/null 2>&1) &
server=$!
sleep 1
profile="$(mktemp -d)"
timeout 120 "$chrome" --headless=new --no-sandbox --disable-gpu --user-data-dir="$profile" --virtual-time-budget=10000 --dump-dom "http://127.0.0.1:$port/" > "$work/dom.html" 2>/dev/null
rm -rf "$profile"
hash="$(sha256sum "$root/ui/icons.js" | cut -d' ' -f1)"
python3 -I - "$work/dom.html" "$here/icons.svg" "$hash" <<'PY'
import html, re, sys
dom = open(sys.argv[1], encoding='utf-8').read()
m = re.search(r'<pre id="out">(.*?)</pre>', dom, re.S)
if not m or not m.group(1).strip():
    sys.exit('the page printed nothing: ' + dom[:300])
symbols = html.unescape(m.group(1)).strip()
if symbols.count('<symbol ') < 100:
    sys.exit('too few symbols: ' + str(symbols.count('<symbol ')))
out = ('<svg xmlns="http://www.w3.org/2000/svg">\n<!-- made by make-icons.sh from ui/icons.js, sha256 ' + sys.argv[3] + '; do not edit -->\n'
       + symbols + '\n</svg>\n')
open(sys.argv[2], 'w', encoding='utf-8').write(out)
print('wrote', sys.argv[2], symbols.count('<symbol '), 'symbols,', len(out), 'bytes')
PY
