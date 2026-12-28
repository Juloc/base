#!/usr/bin/env bash
# Starts the built start app (samples/StartApp) of a working tree with made-up data on localhost and signs a made-up administrator in: for scripts/css-check.mjs.
#   scripts/css-app.sh start <tree> <folder> [database of another start]   prints the address; the session stands in <folder>/sid (cookie startapp_sid)
#   scripts/css-app.sh stop <folder>                                        stops it (and drops the database it made itself)
# Needs a throwaway PostgreSQL: PGCONTAINER (default werk-pg) reachable at PGPORT (default 55439), and a build (dotnet build samples/StartApp).
set -euo pipefail
PG=${PGCONTAINER:-werk-pg}; PGPORT=${PGPORT:-55439}
sql() { docker exec -i "$PG" psql -U postgres -q "$@"; }
if [ "$1" = stop ]; then
  O=$2; kill "$(cat "$O/pid")" 2>/dev/null || true; sleep 0.5
  [ -f "$O/own" ] && sql -c "drop database if exists $(cat "$O/db") with (force)"; rm -rf "$O/data" "$O/pid" "$O/db" "$O/own" "$O/sid"; exit 0
fi
W=$(realpath "$2"); mkdir -p "$3"; O=$(realpath "$3"); DB=${4:-css_$$}; echo "$DB" >"$O/db"
[ -n "${4:-}" ] || { sql -c "create database $DB"; touch "$O/own"; }
PORT=$(python3 -I -c 'import socket;s=socket.socket();s.bind(("127.0.0.1",0));print(s.getsockname()[1])')
D="$W/samples/StartApp"
(cd "$D" && exec env BASE_DB="Host=127.0.0.1;Port=$PGPORT;Database=$DB;Username=postgres" BASE_DATA="$O/data" ASPNETCORE_URLS=http://127.0.0.1:$PORT ASPNETCORE_ENVIRONMENT=Development nohup dotnet bin/Debug/net10.0/StartApp.dll >"$O/log" 2>&1 </dev/null) & echo $! >"$O/pid"
for _ in $(seq 120); do curl -s -o /dev/null -m 1 "http://127.0.0.1:$PORT/api/health" && break; sleep 0.25; done
if [ -z "${4:-}" ]; then
  sql -d "$DB" -c "insert into users (id,name,password_hash,totp_secret,totp_confirmed,roles,state) values ('00000000-0000-7000-8000-000000000001','Probe','!no-password-matches-this','made-up-secret',true,'{admin}','active') on conflict do nothing"
  sql -d "$DB" <"$D/walkthrough-seed.sql" >/dev/null 2>&1 || echo "seed: some rows were not taken (see the seed)" >&2
fi
T=$(head -c 48 /dev/urandom | base64 | tr -dc A-Za-z0-9 | head -c 43); H=$(printf %s "$T" | sha256sum | cut -d' ' -f1); printf %s "$T" >"$O/sid"
sql -d "$DB" -c "insert into sessions (hash,user_id,created_at,last_seen,rotated_at,form_token) values ('$H','00000000-0000-7000-8000-000000000001',now(),now(),now()+interval '60 days','made-up-form-token') on conflict do nothing"
echo "http://127.0.0.1:$PORT"
