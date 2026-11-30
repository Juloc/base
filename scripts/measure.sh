#!/usr/bin/env bash
# Measures the pages of the walking skeleton of 1.0 (samples/Skeleton) in a release build against a throwaway PostgreSQL
# with 10 000 made-up items and a real person with a real session row (a made-up password hash that no password matches, so
# nobody can sign in with it): warms each request, asks it 20 times, prints ONE table (server time by step from Server-Timing,
# the counts of X-Base-Counts, the time curl saw) with a line for the page (GET /) and a line for creating an entry (POST /),
# then the statements PostgreSQL logged for ONE request of each, so a hidden trip (BEGIN, COMMIT, DISCARD ALL, SET) would show. Counts are what CI gates (PageBudgetTests); the milliseconds here are only measured.
# Usage: scripts/measure.sh        Needs: Docker, dotnet, curl, awk.
set -euo pipefail
cd "$(dirname "$0")/.."

WARM=5
RUNS=20
TOKEN="measure-token"
FORM_TOKEN="measure-form-token"
USER_ID="00000000-0000-7000-8000-000000000001"
work="$(mktemp -d)"
name="base-measure-pg-$$"
app_pid=""
cleanup() {
  [ -n "$app_pid" ] && kill "$app_pid" 2>/dev/null && wait "$app_pid" 2>/dev/null || true
  docker rm -f "$name" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

echo "measure: load $(cut -d' ' -f1-3 /proc/loadavg), free memory $(free -m | awk '/^Mem:/ {print $7}') MB"

nice -n 10 dotnet build samples/Skeleton -c Release --nologo -v q >/dev/null

docker run -d --rm --name "$name" -e POSTGRES_DB=base -e POSTGRES_USER=base -e POSTGRES_PASSWORD=test-throwaway \
  -p 127.0.0.1::5432 postgres:18 -c log_statement=all >/dev/null
dbport="$(docker port "$name" 5432/tcp | head -n1 | sed 's/.*://')"
for _ in $(seq 1 60); do
  docker exec "$name" pg_isready -U base -d base >/dev/null 2>&1 && break
  sleep 0.5
done

port=0
for _ in $(seq 1 50); do
  p=$(( (RANDOM % 20000) + 20000 ))
  if ! (exec 3<>"/dev/tcp/127.0.0.1/$p") 2>/dev/null; then port=$p; break; fi
done
[ "$port" -ne 0 ] || { echo "measure: no free port" >&2; exit 1; }

export BASE_DB="Host=127.0.0.1;Port=$dbport;Database=base;Username=base;Password=test-throwaway"
export ASPNETCORE_URLS="http://127.0.0.1:$port"
export ASPNETCORE_ENVIRONMENT=Production
nice -n 10 dotnet "samples/Skeleton/bin/Release/net10.0/Skeleton.dll" >"$work/app.log" 2>&1 &
app_pid=$!
url="http://127.0.0.1:$port"
for _ in $(seq 1 120); do
  [ "$(curl -s -o /dev/null -w '%{http_code}' "$url/" || true)" = "303" ] && break   # answers 303 (to sign-in) once it has migrated and started
  sleep 0.5
done

docker exec -i "$name" psql -q -U base -d base -v ON_ERROR_STOP=1 >/dev/null <<SQL
insert into users (id, name, password_hash, totp_secret, totp_confirmed, roles)
  values ('$USER_ID', 'Measure Person', '!no-password-matches-this', 'made-up-secret', true, '{member}');
insert into sessions (id, hash, user_id, created_at, last_seen, rotated_at, form_token)
  values (gen_random_uuid(), encode(sha256(convert_to('$TOKEN', 'UTF8')), 'hex'), '$USER_ID', now(), now(), now(), '$FORM_TOKEN');
insert into sk_items (id, user_id, title, note, done, created_at)
  select gen_random_uuid(), '$USER_ID', 'Item ' || g, 'A made-up note for item ' || g, g % 3 = 0, now() - g * interval '1 minute'
  from generate_series(1, 10000) g;
analyze sk_items;
SQL

# one request; the headers go to $1, the time curl saw to stdout. A POST sends the form as the page's own form does: the origin and the token.
ask() {
  if [ "$2" = POST ]; then
    curl -s -o /dev/null -D "$1" -w '%{time_starttransfer}\n' -X POST -H "Cookie: skeleton_sid=$TOKEN" -H "Origin: $url" \
      --data-urlencode "title=A made-up entry" --data-urlencode "note=Made up by measure.sh" --data-urlencode "_token=$FORM_TOKEN" "$url$3"
  else
    curl -s -o /dev/null -D "$1" -w '%{time_starttransfer}\n' -H "Cookie: skeleton_sid=$TOKEN" "$url$3"
  fi
}

# median and 95th percentile (nearest rank) of a column of the runs
pct() { awk -v c="$2" '{print $c}' "$1" | sort -n | awk -v p="$3" '{a[NR]=$1} END {i = int((p / 100) * NR + 0.999999); if (i < 1) i = 1; printf "%.1f", a[i]}'; }

# the page, warmed, then asked $RUNS times; one line per request: shell data render total curl_ms. Prints one table row.
measure_row() {
  local method="$1" path="$2" runs="$work/runs-$1"
  for _ in $(seq 1 "$WARM"); do ask "$work/h" "$method" "$path" >/dev/null; done
  : >"$runs"
  for _ in $(seq 1 "$RUNS"); do
    t="$(ask "$work/h" "$method" "$path")"
    tr -d '\r' <"$work/h" | awk -v t="$t" -F': ' 'tolower($1) == "server-timing" {
        n = split($2, parts, ", ")
        for (i = 1; i <= n; i++) { split(parts[i], kv, ";dur="); v[kv[1]] = kv[2] }
      } END { printf "%s %s %s %s %.1f\n", v["shell"], v["data"] == "" ? 0 : v["data"], v["render"] == "" ? 0 : v["render"], v["total"], t * 1000 }' >>"$runs"
  done
  local counts calls trips stmts bytes wtrips wstmts
  counts="$(tr -d '\r' <"$work/h" | awk -F': ' 'tolower($1) == "x-base-counts" {print $2}')"
  calls="$(sed -E 's/.*calls=([0-9]+).*/\1/' <<<"$counts")"
  trips="$(sed -E 's/.*[ ,]trips=([0-9]+).*/\1/' <<<"$counts")"
  stmts="$(sed -E 's/.*[ ,]statements=([0-9]+).*/\1/' <<<"$counts")"
  bytes="$(sed -E 's/.*bytes=([0-9]+).*/\1/' <<<"$counts")"
  wtrips="$(sed -E 's/.*wtrips=([0-9]+).*/\1/' <<<"$counts")"
  wstmts="$(sed -E 's/.*wstatements=([0-9]+).*/\1/' <<<"$counts")"
  printf '%-7s | %-13s | %-13s | %-13s | %-13s | %-13s | %5s | %5s | %5s | %6s | %6s | %7s\n' "$method $path" \
    "$(pct "$runs" 4 50) / $(pct "$runs" 4 95)" "$(pct "$runs" 1 50) / $(pct "$runs" 1 95)" "$(pct "$runs" 2 50) / $(pct "$runs" 2 95)" \
    "$(pct "$runs" 3 50) / $(pct "$runs" 3 95)" "$(pct "$runs" 5 50) / $(pct "$runs" 5 95)" \
    "$calls" "$trips" "$stmts" "$wtrips" "$wstmts" "$(awk -v b="$bytes" 'BEGIN {if (b == 0) print "-"; else printf "%.1f", b / 1000}')"
}

echo
echo "Skeleton, release build, $RUNS requests after $WARM warm-up, 10 000 items, 50 rows a page (times in ms, server steps from Server-Timing; a POST has no data and render step)"
printf '%-7s | %-13s | %-13s | %-13s | %-13s | %-13s | %5s | %5s | %5s | %6s | %6s | %7s\n' request "total p50/p95" "shell p50/p95" "data p50/p95" "render p50/p95" "curl p50/p95" calls trips stmts wtrips wstmts "HTML kB"
measure_row GET /
measure_row POST /

# what PostgreSQL logged for one request of each kind
for kind in GET POST; do
  before="$(docker logs "$name" 2>&1 | wc -l)"
  ask "$work/h" "$kind" / >/dev/null
  sleep 0.5
  echo
  echo "Statements PostgreSQL logged for one $kind /:"
  docker logs "$name" 2>&1 | tail -n +"$((before + 1))" | sed -E 's/^[0-9: .-]+ UTC \[[0-9]+\] //' | cut -c1-220
done
