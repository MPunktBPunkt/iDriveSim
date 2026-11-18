#!/usr/bin/env bash
# End-to-end smoke over host bridge using phone-TCP (reliable).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
HOST="${BT_HOST_SSH:-root@192.168.178.108}"
TIMEOUT="${SMOKE_TIMEOUT:-45}"

cd "$ROOT"
fuser -k 38306/tcp 2>/dev/null || true
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
sleep 0.2

dotnet build src/iDriveSim.Cli/iDriveSim.Cli.csproj -c Release -v q
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- bluez deploy

ssh -f -N -o BatchMode=yes -o ExitOnForwardFailure=yes \
  -L 127.0.0.1:38306:127.0.0.1:38306 "$HOST"
sleep 0.4

CURSOR=$(ssh -o BatchMode=yes "$HOST" "journalctl -u idrivesim-rfcomm-bridge -n 1 -o export 2>/dev/null | sed -n 's/^__CURSOR=//p'" || true)
SINCE=$(date -u +"%Y-%m-%d %H:%M:%S UTC")

LOG=$(mktemp)
echo "starting listen; log=$LOG since=$SINCE"
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- \
  listen --transport bluez --timeout "$TIMEOUT" >"$LOG" 2>&1 &
LISTEN_PID=$!

cleanup() {
  kill "$LISTEN_PID" 2>/dev/null || true
  pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
}
trap cleanup EXIT

ready=0
for i in $(seq 1 80); do
  if ssh -o BatchMode=yes "$HOST" "journalctl -u idrivesim-rfcomm-bridge --since '$SINCE' --no-pager" \
      | grep -q 'phone_tcp_listen'; then
    echo "phone_tcp_listen ready (iter $i)"
    ready=1
    break
  fi
  # fallback: port open on host
  if ssh -o BatchMode=yes "$HOST" "ss -ltn | grep -q '127.0.0.1:38307'"; then
    echo "38307 listening (iter $i)"
    ready=1
    break
  fi
  sleep 0.25
done
if [[ "$ready" != "1" ]]; then
  echo "timeout waiting for phone_tcp_listen" >&2
  echo "----- listen log -----" >&2
  cat "$LOG" >&2 || true
  echo "----- journal -----" >&2
  ssh -o BatchMode=yes "$HOST" "journalctl -u idrivesim-rfcomm-bridge --since '$SINCE' --no-pager" >&2 || true
  exit 2
fi

scp -q -o BatchMode=yes "$ROOT/scripts/bt_host_fake_phone.py" "$HOST:/opt/idrivesim/bt_host_fake_phone.py"
ssh -o BatchMode=yes "$HOST" "python3 /opt/idrivesim/bt_host_fake_phone.py --mode tcp --port 38307 --timeout 20"

for i in $(seq 1 40); do
  if ! kill -0 "$LISTEN_PID" 2>/dev/null; then
    break
  fi
  sleep 0.25
done
wait "$LISTEN_PID" || true
trap - EXIT
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true

echo "===== listen output ====="
cat "$LOG"
if grep -Eq '"BclState": "Active"|"BclState":"Active"|BCL active' "$LOG"; then
  echo "smoke: OK"
  exit 0
fi
echo "smoke: FAIL — BCL not Active" >&2
exit 1
