#!/usr/bin/env bash
# Solo SAS matrix: AcceptAny / Observe / Strict over TCP (+ optional RFCOMM Observe).
# Writes multi-file event logs under LOG_ROOT/<mode>-<stamp>/.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
LOG_ROOT="${LOG_ROOT:-/tmp/idrivesim-events}"
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
REPORT="${REPORT:-/tmp/idrivesim-sas-matrix-$STAMP.json}"
mkdir -p "$LOG_ROOT"
cd "$ROOT"

pass=0
fail=0
note() { echo "===== $* ====="; }

expect_sas_event() {
  local dir="$1" event="$2"
  local f="$dir/sas.jsonl"
  [[ -f "$f" ]] || return 1
  grep -q "\"event\":\"$event\"" "$f"
}

run_tcp() {
  local mode="$1"
  local expect_phone_ok="$2"   # 1|0
  local expect_event="$3"
  local dir="$LOG_ROOT/${mode}-tcp-$STAMP"
  note "TCP sas=$mode log=$dir"
  set +e
  LOG_DIR="$dir" SAS_VERIFY="$mode" PROFILE=etch SMOKE_TIMEOUT=60 \
    bash "$ROOT/scripts/smoke_rfcomm_bcl.sh" >"/tmp/sas-matrix-$mode-tcp.log" 2>&1
  local rc=$?
  set -e
  # find actual run subdir
  local run
  run=$(find "$dir" -mindepth 1 -maxdepth 1 -type d | head -1 || true)
  echo "  smoke_rc=$rc run=$run"
  local ok=1
  if [[ -z "$run" ]]; then
    echo "  FAIL: no event-log run dir" >&2
    ok=0
  else
    ls -la "$run" || true
    if ! expect_sas_event "$run" "$expect_event"; then
      echo "  FAIL: missing sas event $expect_event" >&2
      ok=0
      echo "  --- sas.jsonl ---"; cat "$run/sas.jsonl" 2>/dev/null || true
    fi
    if [[ "$expect_phone_ok" == "1" && "$rc" -ne 0 ]]; then
      echo "  FAIL: expected smoke OK" >&2
      ok=0
    fi
    if [[ "$expect_phone_ok" == "0" && "$rc" -eq 0 ]]; then
      # Strict: phone may fail login_ok; smoke fails — expected
      echo "  note: smoke failed as expected for reject path"
    fi
    # Strict: still want BCL Active + reject event even if smoke fails
    if [[ "$mode" == "strict" ]]; then
      if grep -q 'BCL active\|"BclState": "Active"' /tmp/sas-matrix-strict-tcp.log; then
        echo "  BCL Active despite Strict reject (expected)"
      fi
    fi
  fi
  if [[ "$ok" -eq 1 ]]; then
    echo "  PASS $mode"
    pass=$((pass + 1))
    echo "$mode=pass" >>"$REPORT.lines"
  else
    echo "  FAIL $mode" >&2
    fail=$((fail + 1))
    echo "$mode=fail" >>"$REPORT.lines"
  fi
}

rm -f "$REPORT.lines"
run_tcp accept-any 1 sas_login_ok_tx
run_tcp observe 1 sas_login_ok_tx
# Strict + minimal fake-phone cert/sig → MISSING → LastEvent sas_login_missing_cert_or_sig
run_tcp strict 0 sas_login_missing_cert_or_sig

# Signed TCP: Observe/Strict should reach VALID
note "TCP Observe + sas-signed (expect verify=VALID)"
dir="$LOG_ROOT/observe-signed-tcp-$STAMP"
set +e
LOG_DIR="$dir" SAS_VERIFY=observe SAS_SIGNED=1 PROFILE=etch SMOKE_TIMEOUT=60 \
  bash "$ROOT/scripts/smoke_rfcomm_bcl.sh" >"/tmp/sas-matrix-observe-signed.log" 2>&1
rc=$?
set -e
run=$(find "$dir" -mindepth 1 -maxdepth 1 -type d | head -1 || true)
ok=1
if [[ "$rc" -ne 0 || -z "$run" ]]; then ok=0; fi
if [[ -n "$run" ]] && ! grep -q '"verify":"VALID"' "$run/sas.jsonl"; then
  echo "  FAIL: no verify=VALID in $run/sas.jsonl" >&2
  grep 'sas_login' "$run/sas.jsonl" >&2 || true
  ok=0
fi
if [[ "$ok" -eq 1 ]]; then
  pass=$((pass + 1)); echo "observe_signed=pass" >>"$REPORT.lines"; echo "  PASS observe_signed"
else
  fail=$((fail + 1)); echo "observe_signed=fail" >>"$REPORT.lines"; echo "  FAIL observe_signed" >&2
  tail -20 /tmp/sas-matrix-observe-signed.log >&2 || true
fi

note "TCP Strict + sas-signed (expect AUTHENTICATED + VALID)"
dir="$LOG_ROOT/strict-signed-tcp-$STAMP"
set +e
LOG_DIR="$dir" SAS_VERIFY=strict SAS_SIGNED=1 PROFILE=etch SMOKE_TIMEOUT=60 \
  bash "$ROOT/scripts/smoke_rfcomm_bcl.sh" >"/tmp/sas-matrix-strict-signed.log" 2>&1
rc=$?
set -e
run=$(find "$dir" -mindepth 1 -maxdepth 1 -type d | head -1 || true)
ok=1
if [[ "$rc" -ne 0 || -z "$run" ]]; then ok=0; fi
if [[ -n "$run" ]] && ! grep -q '"verify":"VALID"' "$run/sas.jsonl"; then
  echo "  FAIL: no verify=VALID" >&2
  grep 'sas_login' "$run/sas.jsonl" >&2 || true
  ok=0
fi
if [[ "$ok" -eq 1 ]]; then
  pass=$((pass + 1)); echo "strict_signed=pass" >>"$REPORT.lines"; echo "  PASS strict_signed"
else
  fail=$((fail + 1)); echo "strict_signed=fail" >>"$REPORT.lines"; echo "  FAIL strict_signed" >&2
  tail -20 /tmp/sas-matrix-strict-signed.log >&2 || true
fi

# RFCOMM Observe with bt-analyzer phone (full cert/sig path)
if systemctl is-active --quiet 2>/dev/null; then :; fi
note "RFCOMM Observe (btaz phone)"
set +e
SAS_VERIFY=observe LOG_DIR="$LOG_ROOT/observe-rfcomm-$STAMP" SECONDS_HOLD=35 \
  bash "$ROOT/scripts/lab_btaz_phone_rfcomm.sh" >"/tmp/sas-matrix-observe-rfcomm.log" 2>&1
brc=$?
set -e
run=$(find "$LOG_ROOT/observe-rfcomm-$STAMP" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | head -1 || true)
echo "  btaz_rc=$brc run=$run"
ok=1
if [[ "$brc" -ne 0 || -z "$run" ]]; then
  ok=0
else
  if ! expect_sas_event "$run" "sas_login_ok_tx"; then ok=0; fi
  # Prefer a verify field present (VALID / INVALID / MISSING…)
  if ! grep -q '"verify":' "$run/sas.jsonl"; then
    echo "  WARN: no verify field (phone may omit cert/sig blobs)" >&2
  else
    echo "  verify lines:"; grep '"event":"sas_login' "$run/sas.jsonl" | head -5
  fi
fi
if [[ "$ok" -eq 1 ]]; then
  pass=$((pass + 1))
  echo "observe_rfcomm=pass" >>"$REPORT.lines"
  echo "  PASS observe_rfcomm"
else
  fail=$((fail + 1))
  echo "observe_rfcomm=fail" >>"$REPORT.lines"
  echo "  FAIL observe_rfcomm" >&2
  tail -30 /tmp/sas-matrix-observe-rfcomm.log >&2 || true
fi

python3 - "$REPORT" "$REPORT.lines" "$pass" "$fail" <<'PY'
import json,sys
path, lines, p, f = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4])
results={}
for line in open(lines, encoding="utf-8"):
    k,_,v=line.strip().partition("=")
    if k: results[k]=v
payload={"pass":p,"fail":f,"results":results,"ok": f==0}
open(path,"w",encoding="utf-8").write(json.dumps(payload,indent=2)+"\n")
print(json.dumps(payload, indent=2))
raise SystemExit(0 if f==0 else 1)
PY
