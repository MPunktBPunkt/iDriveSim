#!/usr/bin/env bash
# Lab "ESP phone" stand-in: BCL INIT→HS over host bridge phone-TCP (:38307).
# VHCI ESP classic inquiry/RFCOMM to sibling/CSR is currently Host-is-down /
# empty scan on this host — phone-TCP carries the same BCL bytes the ESP
# phone client would send (see scripts/bt_host_fake_phone.py).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
HOST="${BT_HOST_SSH:-root@192.168.178.108}"
ADAPTER="${BT_ADAPTER:-C8:C9:A3:CB:7B:0A}"
TIMEOUT="${LISTEN_TIMEOUT:-60}"

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
cd "$ROOT"

echo "lab-esp-phone: HU adapter=$ADAPTER host=$HOST"

scp -q -o BatchMode=yes "$ROOT/scripts/bt_host_identity.py" "$HOST:/opt/idrivesim/bt_host_identity.py"
ssh -o BatchMode=yes "$HOST" "python3 /opt/idrivesim/bt_host_identity.py pin --adapter $(printf '%q' "$ADAPTER") --class 0x340408 --name 'BMW 38304' --wait 2 || true"
scp -q -o BatchMode=yes "$ROOT/scripts/bt_host_fake_phone.py" "$HOST:/opt/idrivesim/bt_host_fake_phone.py"

pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
sleep 0.2
ssh -f -N -o BatchMode=yes -o ExitOnForwardFailure=yes \
  -L 127.0.0.1:38306:127.0.0.1:38306 "$HOST"
sleep 0.3

LOG=$(mktemp)
BT_ADAPTER="$ADAPTER" dotnet run --project src/iDriveSim.Cli -c Release --no-build -- \
  listen --transport bluez --timeout "$TIMEOUT" >"$LOG" 2>&1 &
LISTEN_PID=$!

cleanup() { kill "$LISTEN_PID" 2>/dev/null || true; pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true; }
trap cleanup EXIT

ready=0
for _ in $(seq 1 80); do
  if ssh -o BatchMode=yes "$HOST" "ss -ltn | grep -q '127.0.0.1:38307'"; then
    ready=1
    break
  fi
  sleep 0.25
done
if [[ "$ready" != "1" ]]; then
  echo "timeout waiting for phone-tcp :38307" >&2
  cat "$LOG" >&2 || true
  exit 2
fi

echo "lab-esp-phone: sending INIT via phone-tcp"
ssh -o BatchMode=yes "$HOST" "python3 /opt/idrivesim/bt_host_fake_phone.py --mode tcp --port 38307 --timeout 20"

# BlueZ listen stays up after Active (WD path); stop once Active is logged.
for _ in $(seq 1 40); do
  if grep -q 'BCL active' "$LOG" 2>/dev/null; then
    break
  fi
  sleep 0.25
done
kill "$LISTEN_PID" 2>/dev/null || true
wait "$LISTEN_PID" 2>/dev/null || true
trap - EXIT
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true

echo "===== listen ====="
cat "$LOG"
if grep -Eq 'BCL active|"BclState": "Active"' "$LOG"; then
  echo "lab-esp-phone: OK (BCL Active)"
  exit 0
fi
echo "lab-esp-phone: FAIL" >&2
exit 1
