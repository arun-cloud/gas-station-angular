#!/usr/bin/env bash
# Quiet build/test runner for AI threads and humans.
# Prints a one-line result per step, and only the error lines when a step fails.
# Full logs: .logs/<step>.log
# Usage: scripts/check.sh web|api|all
set -uo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
LOGS="$ROOT/.logs"
mkdir -p "$LOGS"
export CI=1 NG_CLI_ANALYTICS=false DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
STATUS=0

run() { # name dir pattern command...
  local name="$1" dir="$2" pattern="$3"; shift 3
  local log="$LOGS/$name.log"
  if (cd "$ROOT/$dir" && "$@") >"$log" 2>&1; then
    echo "OK    $name"
  else
    STATUS=1
    echo "FAIL  $name  (full log: .logs/$name.log)"
    grep -E "$pattern" "$log" | grep -v '^\s*$' | sort -u | head -40
    echo "----- last lines -----"
    tail -15 "$log"
  fi
}

web() {
  [ -d "$ROOT/web/node_modules" ] || (cd "$ROOT/web" && npm ci --no-audit --no-fund --loglevel=error >"$LOGS/npm.log" 2>&1) || { echo "FAIL  npm ci (see .logs/npm.log)"; STATUS=1; return; }
  run web-build web "ERROR|error TS|NG[0-9]+|✘" npx ng build --configuration development
  run web-test  web "FAIL|✗|×|AssertionError|Error:|expected" npx ng test --watch=false
}

api() {
  run api-build api "error [A-Z]+[0-9]+" dotnet build --nologo -v q -clp:ErrorsOnly
  run api-test  api "Failed |\[FAIL\]|Error Message|Assert\.|error [A-Z]+[0-9]+|Passed!|Failed!" \
    dotnet test --nologo -v q --no-build --logger "console;verbosity=minimal"
  grep -hE "Passed!|Failed!" "$LOGS/api-test.log" 2>/dev/null | head -3
}

case "${1:-all}" in
  web) web ;;
  api) api ;;
  all) api; web ;;
  *) echo "usage: scripts/check.sh web|api|all"; exit 2 ;;
esac
exit $STATUS
