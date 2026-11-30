#!/usr/bin/env bash
# Measures the pages of the walking skeleton of 1.0 (samples/Skeleton) in a release build against a throwaway PostgreSQL
# with 10 000 made-up items: warms the page, asks it 20 times, prints ONE table (server time by step from Server-Timing,
# the counts of X-Base-Counts, the time curl saw), then the statements PostgreSQL logged for ONE request, so a hidden trip
# (BEGIN, COMMIT, DISCARD ALL, SET) would show. Counts are what CI gates (PageBudgetTests); the milliseconds here are only measured.
# Usage: scripts/measure.sh        Needs: Docker, dotnet, curl, awk.
set -euo pipefail
cd "$(dirname "$0")/.."

WARM=5
RUNS=20
TOKEN="measure-token"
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
  [ "$(curl -s -o /dev/null -w '%{http_code}' "$url/" || true)" = "401" ] && break   # answers 401 once it has migrated and started
  sleep 0.5
done

docker exec -i "$name" psql -q -U base -d base -v ON_ERROR_STOP=1 >/dev/null <<SQL
insert into sk_sessions values (sha256(convert_to('$TOKEN', 'UTF8')), '00000000-0000-7000-8000-000000000001', 'Measure Person', 'member', 'de');
insert into sk_items (id, user_id, title, note, done, created_at)
  select gen_random_uuid(), '00000000-0000-7000-8000-000000000001', 'Item ' || g, 'A made-up note for item ' || g, g % 3 = 0, now() - g * interval '1 minute'
  from generate_series(1, 10000) g;
analyze sk_items;
SQL

ask() { curl -s -o /dev/null -D "$1" -w '%{time_starttransfer}\n' -H "Cookie: session=$TOKEN" "$url$2"; }

# the page, warmed, then asked $RUNS times; one line per request: shell data render total curl_ms
page="/"
for _ in $(seq 1 "$WARM"); do ask "$work/h" "$page" >/dev/null; done
: >"$work/runs"
for _ in $(seq 1 "$RUNS"); do
  t="$(ask "$work/h" "$page")"
  tr -d '\r' <"$work/h" | awk -v t="$t" -F': ' 'tolower($1) == "server-timing" {
      n = split($2, parts, ", ")
      for (i = 1; i <= n; i++) { split(parts[i], kv, ";dur="); v[kv[1]] = kv[2] }
    } END { printf "%s %s %s %s %.1f\n", v["shell"], v["data"], v["render"], v["total"], t * 1000 }' >>"$work/runs"
done
counts="$(tr -d '\r' <"$work/h" | awk -F': ' 'tolower($1) == "x-base-counts" {print $2}')"
calls="$(sed -E 's/.*calls=([0-9]+).*/\1/' <<<"$counts")"
trips="$(sed -E 's/.*trips=([0-9]+).*/\1/' <<<"$counts")"
stmts="$(sed -E 's/.*statements=([0-9]+).*/\1/' <<<"$counts")"
bytes="$(sed -E 's/.*bytes=([0-9]+).*/\1/' <<<"$counts")"

# median and 95th percentile (nearest rank) of a column of the runs
pct() { awk -v c="$1" '{print $c}' "$work/runs" | sort -n | awk -v p="$2" '{a[NR]=$1} END {i = int((p / 100) * NR + 0.999999); if (i < 1) i = 1; printf "%.1f", a[i]}'; }

echo
echo "Skeleton, release build, $RUNS requests after $WARM warm-up, 10 000 items, 50 rows a page (times in ms, server steps from Server-Timing)"
printf '%-5s | %-13s | %-13s | %-13s | %-13s | %-13s | %5s | %5s | %5s | %7s\n' page "total p50/p95" "shell p50/p95" "data p50/p95" "render p50/p95" "curl p50/p95" calls trips stmts "HTML kB"
printf '%-5s | %-13s | %-13s | %-13s | %-13s | %-13s | %5s | %5s | %5s | %7s\n' "$page" \
  "$(pct 4 50) / $(pct 4 95)" "$(pct 1 50) / $(pct 1 95)" "$(pct 2 50) / $(pct 2 95)" "$(pct 3 50) / $(pct 3 95)" "$(pct 5 50) / $(pct 5 95)" \
  "$calls" "$trips" "$stmts" "$(awk -v b="$bytes" 'BEGIN {printf "%.1f", b / 1000}')"

# what PostgreSQL logged for one request
before="$(docker logs "$name" 2>&1 | wc -l)"
ask "$work/h" "$page" >/dev/null
sleep 0.5
echo
echo "Statements PostgreSQL logged for one request of $page:"
docker logs "$name" 2>&1 | tail -n +"$((before + 1))" | sed -E 's/^[0-9: .-]+ UTC \[[0-9]+\] //' | cut -c1-220
