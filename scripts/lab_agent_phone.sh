#!/usr/bin/env bash
# iDriveSim-Lab: Lab Agent auf dem OnePlus ansprechen (HTTP über adb forward).
# Quelle: mobile/android-lab — siehe docs/LAB-AGENT-PHONE.md
set -euo pipefail
MOBILE_ROOT="${MOBILE_ROOT:-/home/martin/projects/mobile}"
AGENT_PORT="${LAB_AGENT_PORT:-18765}"
IP="${ONEPLUS_IP:-192.168.178.43}"
PORT="${ONEPLUS_ADB_PORT:-}"
if [[ -z "$PORT" && -n "${ADB_SERIAL:-}" ]]; then
  DEV="$ADB_SERIAL"
elif [[ -z "$PORT" ]]; then
  PORT="$(adb devices 2>/dev/null | awk -v ip="$IP" '$1 ~ ip":" && $2=="device" { split($1,a,":"); print a[2]; exit }')"
  PORT="${PORT:-40777}"
  DEV="${ADB_SERIAL:-${IP}:${PORT}}"
else
  DEV="${ADB_SERIAL:-${IP}:${PORT}}"
fi

cmd="${1:-status}"
shift || true

forward() {
  adb connect "${IP}:${PORT}" >/dev/null 2>&1 || true
  adb -s "$DEV" forward "tcp:${AGENT_PORT}" "tcp:${AGENT_PORT}"
}

case "$cmd" in
  forward) forward; echo "OK forward ${AGENT_PORT}" ;;
  health)
    forward
    curl -sf "http://127.0.0.1:${AGENT_PORT}/api/health"
    echo
    ;;
  bond-bmw)
    forward
    curl -sf -X POST "http://127.0.0.1:${AGENT_PORT}/api/bt/bond-bmw"
    echo
    for _ in 1 2 3 4 5 6 7 8; do
      curl -sf -X POST "http://127.0.0.1:${AGENT_PORT}/api/ui/confirm-pairing" >/dev/null 2>&1 || true
      sleep 1
    done
    ;;
  rfcomm-probe)
    mac="${1:-00:1A:7D:DA:71:02}"
    forward
    curl -sf -X POST "http://127.0.0.1:${AGENT_PORT}/api/bt/rfcomm-probe" \
      -H 'Content-Type: application/json' \
      -d "{\"address\":\"${mac}\",\"channel\":6,\"timeoutMs\":8000}"
    echo
    ;;
  prep-sim)
    # Vor Real-BT-Listen: Host via Runbook; Phone via Agent
    forward
    if ! curl -sf "http://127.0.0.1:${AGENT_PORT}/api/health" >/dev/null; then
      echo "Lab Agent nicht erreichbar — ${MOBILE_ROOT}/android-lab/scripts/adb-agent-install.sh" >&2
      exit 1
    fi
    bash "${MOBILE_ROOT}/android-lab/scripts/adb-bt-bmw-pair.sh" agent-only 2>/dev/null || \
      curl -sf -X POST "http://127.0.0.1:${AGENT_PORT}/api/bt/bond-bmw" || true
  ;;
  install)
    exec "${MOBILE_ROOT}/android-lab/scripts/adb-agent-install.sh" "$@"
    ;;
  *)
    echo "Usage: $0 {forward|health|bond-bmw|rfcomm-probe [mac]|prep-sim|install}" >&2
    exit 1
    ;;
esac