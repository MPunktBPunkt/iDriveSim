#!/usr/bin/env bash
# Cross-repo air test: bt-analyzer phone client (PhoneUSB) → iDriveSim HU (.87) RFCOMM ch6.
# Requires host already in iDriveSim mode (scripts/lab_switch_to_idrivesim.sh).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=lab_host_lib.sh
source "$ROOT/scripts/lab_host_lib.sh"

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
SECONDS_HOLD="${SECONDS_HOLD:-40}"
SESSION_ID="${SESSION_ID:-LAB_BTAZ_PHONE_$(date -u +%Y%m%dT%H%M%SZ)}"
LISTEN_LOG="${LISTEN_LOG:-/tmp/idrivesim-btaz-phone-listen.log}"
PHONE_LOG="${PHONE_LOG:-/tmp/idrivesim-btaz-phone.log}"
SAS_VERIFY="${SAS_VERIFY:-accept-any}"
LOG_DIR="${LOG_DIR:-/tmp/idrivesim-events}"

cd "$ROOT"
lab_local_cleanup_listen
lab_stage_btaz_phone

if ! lab_ssh "systemctl is-active idrivesim-rfcomm-bridge" | grep -q active; then
  echo "bridge inactive — run scripts/lab_switch_to_idrivesim.sh first" >&2
  exit 2
fi

ssh -f -N -o BatchMode=yes -o ExitOnForwardFailure=yes \
  -L 127.0.0.1:38306:127.0.0.1:38306 "$BT_HOST_SSH"
sleep 0.4

rm -f "$LISTEN_LOG" "$PHONE_LOG"
mkdir -p "$LOG_DIR"
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- \
  listen --transport bluez --timeout "$((SECONDS_HOLD + 30))" \
  --sas-verify "$SAS_VERIFY" --log-dir "$LOG_DIR" >"$LISTEN_LOG" 2>&1 &
LISTEN_PID=$!

cleanup() {
  kill "$LISTEN_PID" 2>/dev/null || true
  pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
}
trap cleanup EXIT

# phone-TCP :38307 listens on the BlueZ host, not in this LXC
ready=0
for _ in $(seq 1 80); do
  if lab_ssh "ss -ltn | grep -q '127.0.0.1:38307'"; then ready=1; break; fi
  if grep -q 'phone_tcp_listen\|waiting for peer' "$LISTEN_LOG" 2>/dev/null && \
     lab_ssh "ss -ltn | grep -q '127.0.0.1:38306'"; then
    # HU forward up; give bridge a moment to open phone-tcp after client connect
    sleep 0.5
    if lab_ssh "ss -ltn | grep -q '127.0.0.1:38307'"; then ready=1; break; fi
  fi
  sleep 0.25
done
if [[ "$ready" != "1" ]]; then
  echo "timeout waiting for host phone_tcp :38307" >&2
  cat "$LISTEN_LOG" >&2 || true
  lab_ssh "ss -ltn | grep 3830 || true; journalctl -u idrivesim-rfcomm-bridge -n 15 --no-pager" >&2 || true
  exit 2
fi

set +e
lab_ssh "cd /tmp/btaz-phone; python3 bcl_dummy_hu_agent.py phone \
  --adapter-bd $BT_PHONE_ADAPTER \
  --hu-bd $BT_ADAPTER \
  --channel $BT_CHANNEL \
  --seconds $SECONDS_HOLD \
  --full-client --mybmw-sim \
  --session-id $SESSION_ID \
  --log /tmp/btaz-phone-run/${SESSION_ID}.jsonl \
  --origin lab --source idrivesim-cross" | tee "$PHONE_LOG"
PHONE_RC=${PIPESTATUS[0]}
set -e

for _ in $(seq 1 40); do
  kill -0 "$LISTEN_PID" 2>/dev/null || break
  sleep 0.25
done
kill "$LISTEN_PID" 2>/dev/null || true
wait "$LISTEN_PID" 2>/dev/null || true
trap - EXIT
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true

ok=1
if ! grep -Eq 'BCL active|"BclState": "Active"' "$LISTEN_LOG"; then
  echo "btaz-phone: FAIL — BCL not Active" >&2
  ok=0
fi
if ! grep -Eq 'auth=Authenticated|AUTHENTICATED' "$LISTEN_LOG" "$PHONE_LOG"; then
  echo "btaz-phone: FAIL — not AUTHENTICATED" >&2
  ok=0
fi
if [[ "$PHONE_RC" -ne 0 ]]; then
  echo "btaz-phone: FAIL — phone exit $PHONE_RC" >&2
  ok=0
fi

if [[ "$ok" -eq 1 ]]; then
  echo "btaz-phone: OK (session=$SESSION_ID seconds=$SECONDS_HOLD)"
  exit 0
fi
exit 1
