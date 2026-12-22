#!/usr/bin/env bash
# The device side of the offline lists in a real browser (decision 908, docs/FLOWS.md): a throwaway start app with --offline-demo, the flows of samples/StartApp/flows-offline at 375 and 1440 px (network off, on and slow,
# two tabs, two devices, two people). Needs Docker and Chromium, like every flow. Exit code of the flows.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
export WALK_APP_ARGS=--offline-demo
export FLOW_SEED="$here/../samples/StartApp/flows-offline/seed.sql"
exec bash "$here/walkthrough.sh" --flows "$here"/../samples/StartApp/flows-offline/*.flow
