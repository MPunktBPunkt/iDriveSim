#!/usr/bin/env bash
# Solo lab regression (no real phone): unit + switch + TCP etch + eligibility + btaz RFCOMM.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
cd "$ROOT"

REPORT="${REPORT:-/tmp/idrivesim-solo-regression.json}"
TMP=$(mktemp)
trap 'rm -f "$TMP"' EXIT

pass=0
fail=0
run() {
  local name="$1"; shift
  echo "===== $name ====="
  if "$@"; then
    echo "$name=pass" >>"$TMP"
    pass=$((pass + 1))
    echo "===== $name PASS ====="
  else
    echo "$name=fail" >>"$TMP"
    fail=$((fail + 1))
    echo "===== $name FAIL =====" >&2
  fi
}

run unit dotnet test iDriveSim.sln -c Release --nologo
run switch bash "$ROOT/scripts/lab_switch_to_idrivesim.sh"
run tcp_etch env PROFILE=etch SMOKE_TIMEOUT=60 bash "$ROOT/scripts/smoke_rfcomm_bcl.sh"
run eligibility env HOLD_S="${HOLD_S:-60}" bash "$ROOT/scripts/lab_eligibility_hold.sh"
run btaz_rfcomm env SECONDS_HOLD="${SECONDS_HOLD:-40}" bash "$ROOT/scripts/lab_btaz_phone_rfcomm.sh"

python3 - "$REPORT" "$TMP" <<'PY'
import json, sys, datetime
report_path, tmp = sys.argv[1], sys.argv[2]
results = {}
for line in open(tmp, encoding="utf-8"):
    k, _, v = line.strip().partition("=")
    if k:
        results[k] = v
payload = {
    "ts": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "results": results,
    "ok": all(v == "pass" for v in results.values()) and bool(results),
}
open(report_path, "w", encoding="utf-8").write(json.dumps(payload, indent=2) + "\n")
print(json.dumps(payload, indent=2))
raise SystemExit(0 if payload["ok"] else 1)
PY

echo "solo-regression: wrote $REPORT"
