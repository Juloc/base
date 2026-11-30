#!/usr/bin/env bash
# The pictures of the README (DOC-04, DOC-05), made again from nothing:
#   a throwaway stack under its own Compose project (no published port, so it runs next to anything else), the first account with a
#   random password nobody keeps, made-up data, and every page of PAGES at 375 px and wide, light and dark. Playwright for Python runs
#   in its own image inside the app's network (Microsoft's image with the browsers, plus the library of the same version, built once and
#   kept as <project>:shots); nothing is installed in the repository. The pictures land in docs/screenshots/, and the
#   stack is removed with its volumes. Every name and text below is invented (SEC-06).
#
# Usage: dev/screenshots.sh                 keep the stack afterwards: SHOTS_KEEP=1 dev/screenshots.sh     remove it: dev/screenshots.sh down
#   The runner image stays for the next run; remove it with: docker image rm <project>:shots-<version>
#   SHOTS_COMPOSE  the Compose file (default: docker-compose.yml of the repository)       SHOTS_OUT  where the pictures go (default: docs/screenshots)
#   SHOTS_ONLY     only these pages, by name (e.g. "list settings")
#
# What an app changes: PAGES (name and address of each page) and the function seed() in the Python part (the made-up data, through the API).
# The rest stays as it is. Made from the base (templates/app/screenshots.sh); a page that is wider than the screen is reported (MOBILE-02).
set -euo pipefail
repo="$(git rev-parse --show-toplevel 2>/dev/null || (cd "$(dirname "$0")/.." && pwd))"     # the repository; dev/.. when it is no git repository yet
cd "$repo"

# ---- the pages: "name=address" (an address of the app: a path, with #/ for a page of the router) ----
PAGES="${SHOTS_PAGES:-list=/#/ days=/#/days settings=/#/settings}"
# the runner: Microsoft's image brings the browsers, the library of the SAME version comes from PyPI. Look both up before changing them
# (C-17): the tag list of playwright/python at Microsoft's registry, and the package playwright at PyPI.
PLAYWRIGHT="1.65.2"
BASE_IMAGE="mcr.microsoft.com/playwright/python:v$PLAYWRIGHT-noble"

compose="${SHOTS_COMPOSE:-docker-compose.yml}"
out="${SHOTS_OUT:-docs/screenshots}"
project="$(basename "$repo" | tr 'A-Z_' 'a-z-')-shots"
work="$(mktemp -d)"
override="$work/no-port.yml"
printf 'services:\n  app:\n    ports: !reset []\n' > "$override"
dc() { docker compose -p "$project" -f "$compose" -f "$override" "$@"; }
teardown() { [ "${SHOTS_KEEP:-}" = 1 ] || dc down -v --remove-orphans >/dev/null 2>&1 || true; rm -rf "$work"; }

if [ "${1:-}" = down ]; then dc down -v --remove-orphans; rm -rf "$work"; exit; fi

# a fresh stack: no account yet, so the app writes a setup code to its log
dc down -v --remove-orphans >/dev/null 2>&1 || true
trap teardown EXIT
dc up -d --build --quiet-pull >"$work/stack.log" 2>&1 || { cat "$work/stack.log" >&2; echo "The stack did not start." >&2; exit 1; }
code=""
for _ in $(seq 1 90); do
  code="$(dc logs app 2>&1 | sed -n 's/.*enter this setup code: \([A-Za-z0-9-]*\).*/\1/p' | tail -1)"
  [ -n "$code" ] && break; sleep 1
done
[ -n "$code" ] || { echo "No setup code in the log: the app did not come up (docker compose -p $project logs app)." >&2; exit 2; }
app="$(dc ps -q app)"
IMAGE="$project:shots-$PLAYWRIGHT"
docker image inspect "$IMAGE" >/dev/null 2>&1 || printf 'FROM %s\nRUN pip install --no-cache-dir --break-system-packages playwright==%s\n' "$BASE_IMAGE" "$PLAYWRIGHT" \
  | docker build -q -t "$IMAGE" - >"$work/image.log" 2>&1 || { cat "$work/image.log" >&2; echo "The runner image did not build." >&2; exit 1; }

# rootless Docker: root in the container is this user on the host; otherwise run as this user, so the pictures belong to them
user="$(id -u):$(id -g)"
if docker info -f '{{.SecurityOptions}}' 2>/dev/null | grep -q rootless; then user=0:0; fi
mkdir -p "$work/out"
docker run --rm -i --network "container:$app" -u "$user" -e HOME=/tmp -e SHOTS_SETUP_CODE="$code" -e SHOTS_PAGES="$PAGES" -e SHOTS_ONLY="${SHOTS_ONLY:-}" \
  -v "$work/out:/out" "$IMAGE" python3 - <<'PY'
import base64, hashlib, hmac, json, os, secrets, struct, sys, time
from playwright.sync_api import sync_playwright

URL = 'http://127.0.0.1:8080'
API = {'X-Base': '1', 'Origin': URL, 'Content-Type': 'application/json'}     # the base refuses a change without the header and its own origin (SEC-04)
SIZES = {'phone': dict(viewport={'width': 375, 'height': 812}, is_mobile=True, has_touch=True, device_scale_factor=2),
         'wide': dict(viewport={'width': 1440, 'height': 960}, device_scale_factor=1)}

def totp(secret):
    """The code of the authenticator (RFC 6238: SHA-1, 6 digits, 30 seconds), as the base checks it."""
    key = base64.b32decode(secret.replace(' ', '').upper() + '=' * (-len(secret.replace(' ', '')) % 8))
    mac = hmac.new(key, struct.pack('>Q', int(time.time()) // 30), hashlib.sha1).digest()
    o = mac[-1] & 15
    return '%06d' % ((struct.unpack('>I', mac[o:o + 4])[0] & 0x7fffffff) % 1000000)

def call(request, method, path, body=None):
    r = request.fetch(URL + path, method=method, headers=API, data=json.dumps(body) if body is not None else None)
    if not r.ok: sys.exit(f'{method} {path}: {r.status} {r.text()[:200]}')
    return r.json() if r.text() else None

def seed(api):
    """The made-up data of the pictures (the start app's list). An app writes its own here, through its API."""
    for title, note in [('Buy oat milk', 'The barista kind'), ('Call the plumber', 'Kitchen tap drips'), ('Return library books', 'Due on Friday'),
                        ('Plan the weekend trip', 'Lake or mountains?'), ('Water the plants', ''), ('Book a dentist appointment', 'Morning works best')]:
        api('POST', '/api/items', {'title': title, 'note': note})

pages = [p.split('=', 1) for p in os.environ['SHOTS_PAGES'].split()]
only = os.environ.get('SHOTS_ONLY', '').split()
os.makedirs('/out/screenshots', exist_ok=True)
wider = []
with sync_playwright() as pw:
    browser = pw.chromium.launch()
    setup = browser.new_context()
    code, user, password = os.environ['SHOTS_SETUP_CODE'], 'alex', secrets.token_urlsafe(24)     # a password nobody keeps
    begun = call(setup.request, 'POST', '/api/setup/begin', {'code': code, 'user': user, 'password': password})
    call(setup.request, 'POST', '/api/setup/finish', {'code': code, 'user': user, 'totp': totp(begun['secret'])})
    seed(lambda m, p, b=None: call(setup.request, m, p, b))
    state = setup.storage_state()
    setup.close()
    for size, opts in SIZES.items():
        for scheme in ('light', 'dark'):
            ctx = browser.new_context(storage_state=state, color_scheme=scheme, locale='en-GB', service_workers='block', **opts)
            ctx.add_init_script(f"try {{ localStorage.setItem('base.scheme', '{scheme}'); localStorage.setItem('base.lang', 'en'); }} catch (e) {{}}")
            page = ctx.new_page()
            for name, path in pages:
                if only and name not in only: continue
                page.goto(URL + path, wait_until='networkidle')
                page.wait_for_timeout(600)
                if page.evaluate('document.documentElement.scrollWidth > innerWidth + 1'): wider.append(f'{name} {size} {scheme}')
                page.screenshot(path=f'/out/screenshots/{name}-{size}-{scheme}.png', full_page=False)
            ctx.close()
    browser.close()
if wider: print('WIDER THAN THE SCREEN (MOBILE-02): ' + ', '.join(wider))
PY

# smaller: 256 colours, no metadata, when ImageMagick is there
mkdir -p "$out"
for f in "$work/out/screenshots/"*.png; do
  if command -v magick >/dev/null; then magick "$f" -strip -dither None -colors 256 "PNG8:$out/$(basename "$f")"; else cp "$f" "$out/"; fi
done
ls -l "$out"/*.png
