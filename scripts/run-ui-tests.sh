#!/usr/bin/env bash
# One command for the Playwright UI tests: starts the backend and the Vite dev server on
# THROWAWAY data (a temp HOME + CALYPSOV_DATA_FOLDER, never your real settings or Downloads),
# runs the tests, then stops only the processes it started.
#   ./scripts/run-ui-tests.sh [extra playwright args]
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UI_DIR="$ROOT/Calypsov/UserInterface"

# The backend MUST be ours (throwaway data), so port 8000 has to be free. A Vite server already on
# 5173 is fine to reuse (it only serves the UI and proxies /api to port 8000); it is left running.
if lsof -ti:8000 -sTCP:LISTEN >/dev/null 2>&1; then
  echo "Port 8000 is in use (is the app running on your real data?). Stop it first; the tests need a throwaway backend there." >&2
  exit 1
fi
REUSE_VITE=false
if lsof -ti:5173 -sTCP:LISTEN >/dev/null 2>&1; then
  REUSE_VITE=true
  echo "Reusing the Vite dev server already running on 5173 (it will be left running)."
fi

SANDBOX="$(mktemp -d "${TMPDIR:-/tmp}/calypsov-ui-test.XXXXXX")"
mkdir -p "$SANDBOX/home/Downloads" "$SANDBOX/data"
STARTED_PORTS=()

cleanup() {
  for port in "${STARTED_PORTS[@]:-}"; do
    [ -n "$port" ] && lsof -ti:"$port" -sTCP:LISTEN 2>/dev/null | xargs kill 2>/dev/null
  done
  pkill -9 -f "$ROOT/Calypsov/bin/Debug/net8.0/Calypsov" 2>/dev/null
  rm -rf "$SANDBOX"
}
trap cleanup EXIT

wait_for() { # url, name
  for _ in $(seq 1 90); do curl -sf "$1" >/dev/null && return 0; sleep 1; done
  echo "$2 did not start in time. Log: $SANDBOX/$2.log" >&2; cat "$SANDBOX/$2.log" | tail -20 >&2; return 1
}

[ -d "$UI_DIR/node_modules" ] || (cd "$UI_DIR" && npm ci --legacy-peer-deps)

if [ "$REUSE_VITE" = false ]; then
  (cd "$UI_DIR" && nohup npm run dev > "$SANDBOX/vite.log" 2>&1 &)
  STARTED_PORTS+=(5173)
fi
wait_for http://localhost:5173 vite || exit 1

(cd "$ROOT/Calypsov" && HOME="$SANDBOX/home" CALYPSOV_DATA_FOLDER="$SANDBOX/data" nohup dotnet run > "$SANDBOX/backend.log" 2>&1 &)
STARTED_PORTS+=(8000)
wait_for http://localhost:8000/api/profiles backend || exit 1

cd "$UI_DIR" && CALYPSOV_TEST_HOME="$SANDBOX/home" npx playwright test --reporter=list "$@"
