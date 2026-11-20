#!/usr/bin/env bash
# End-to-end smoke over host bridge using phone-TCP (reliable).
# PROFILE=hs|etch (default etch) — etch exercises SAS challenge/login/caps.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
HOST="${BT_HOST_SSH:-root@192.168.178.108}"
TIMEOUT="${SMOKE_TIMEOUT:-60}"
PROFILE="${PROFILE:-etch}"
SAS_VERIFY="${SAS_VERIFY:-accept-any}"
SAS_SIGNED="${SAS_SIGNED:-0}"
LOG_DIR="${LOG_DIR:-}"

cd "$ROOT"
# Stop leftover listen loops that hold the SSH forward / session
pkill -f 'idrivesim-listen-loop' 2>/dev/null || true
pkill -f 'idrivesim listen --transport bluez' 2>/dev/null || true
fuser -k 38306/tcp 2>/dev/null || true
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
sleep 0.3

dotnet build src/iDriveSim.Cli/iDriveSim.Cli.csproj -c Release -v q
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- bluez deploy

ssh -f -N -o BatchMode=yes -o ExitOnForwardFailure=yes \
  -L 127.0.0.1:38306:127.0.0.1:38306 "$HOST"
sleep 0.4

SINCE=$(date -u +"%Y-%m-%d %H:%M:%S UTC")

LOG=$(mktemp)
LISTEN_ARGS=(listen --transport bluez --timeout "$TIMEOUT" --sas-verify "$SAS_VERIFY")
if [[ -n "$LOG_DIR" ]]; then
  mkdir -p "$LOG_DIR"
  LISTEN_ARGS+=(--log-dir "$LOG_DIR")
fi
echo "starting listen; log=$LOG since=$SINCE profile=$PROFILE sas=$SAS_VERIFY log_dir=${LOG_DIR:-none}"
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- \
  "${LISTEN_ARGS[@]}" >"$LOG" 2>&1 &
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
PHONE_LOG=$(mktemp)
PHONE_ARGS=(--mode tcp --port 38307 --profile "$PROFILE" --timeout 25)
if [[ "$SAS_SIGNED" == "1" || "$SAS_SIGNED" == "true" ]]; then
  PHONE_ARGS+=(--sas-signed)
fi
set +e
ssh -o BatchMode=yes "$HOST" \
  "python3 /opt/idrivesim/bt_host_fake_phone.py ${PHONE_ARGS[*]}" \
  | tee "$PHONE_LOG"
PHONE_RC=${PIPESTATUS[0]}
set -e

for i in $(seq 1 40); do
  if ! kill -0 "$LISTEN_PID" 2>/dev/null; then
    break
  fi
  sleep 0.25
done
wait "$LISTEN_PID" || true
trap - EXIT
pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true

echo "===== phone output ====="
cat "$PHONE_LOG"
echo "===== listen output ====="
cat "$LOG"

ok=1
if ! grep -Eq '"BclState": "Active"|"BclState":"Active"|BCL active' "$LOG"; then
  echo "smoke: FAIL — BCL not Active" >&2
  ok=0
fi
if [[ "$PROFILE" == "etch" ]]; then
  if ! grep -q 'sas_challenge_tx\|etch_tx' "$LOG"; then
    echo "smoke: FAIL — no etch challenge in listen log" >&2
    ok=0
  fi
  if ! grep -q 'sas_login_ok_tx\|login=' "$LOG"; then
    echo "smoke: FAIL — no sas login ok in listen log" >&2
    ok=0
  fi
  if [[ "$PHONE_RC" -ne 0 ]]; then
    echo "smoke: FAIL — fake phone exit $PHONE_RC" >&2
    ok=0
  fi
  if ! grep -q '"profile":"etch".*"ok":true\|"ok":true.*"profile":"etch"' "$PHONE_LOG"; then
    # phone logs done with ok+profile
    if ! grep -q '"event":"done".*"ok":true' "$PHONE_LOG"; then
      echo "smoke: FAIL — phone etch profile not done ok" >&2
      ok=0
    fi
  fi
fi

if [[ "$ok" -eq 1 ]]; then
  echo "smoke: OK (profile=$PROFILE)"
  exit 0
fi
exit 1
