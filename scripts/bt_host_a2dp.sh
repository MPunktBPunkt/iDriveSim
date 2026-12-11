#!/usr/bin/env bash
# PipeWire + WirePlumber on the Proxmox BlueZ *host* so Android can complete
# A2DP connect ("Protocol not available" without this → paired but not connected).
set -euo pipefail

RUNTIME="${XDG_RUNTIME_DIR:-/run/user/0}"
ACTION="${1:-start}"

start() {
  mkdir -p "$RUNTIME"
  chmod 700 "$RUNTIME" 2>/dev/null || true
  export XDG_RUNTIME_DIR="$RUNTIME"
  if pgrep -u root -x pipewire >/dev/null && pgrep -u root -x wireplumber >/dev/null; then
    echo "bt-a2dp: pipewire + wireplumber already running"
    return 0
  fi
  pkill -u root -x wireplumber 2>/dev/null || true
  pkill -u root -x pipewire 2>/dev/null || true
  sleep 0.3
  nohup pipewire >/var/log/idrivesim-pipewire.log 2>&1 &
  sleep 1
  nohup wireplumber >/var/log/idrivesim-wireplumber.log 2>&1 &
  sleep 2
  if ! pgrep -u root -x pipewire >/dev/null || ! pgrep -u root -x wireplumber >/dev/null; then
    echo "bt-a2dp: failed to start — see /var/log/idrivesim-pipewire.log" >&2
    return 1
  fi
  echo "bt-a2dp: started (XDG_RUNTIME_DIR=$RUNTIME)"
}

stop() {
  pkill -u root -x wireplumber 2>/dev/null || true
  pkill -u root -x pipewire 2>/dev/null || true
  echo "bt-a2dp: stopped"
}

status() {
  if pgrep -u root -x pipewire >/dev/null && pgrep -u root -x wireplumber >/dev/null; then
  echo "bt-a2dp: running"
  else
  echo "bt-a2dp: stopped"
  fi
}

case "$ACTION" in
  start) start ;;
  stop) stop ;;
  restart) stop; start ;;
  status) status ;;
  *) echo "usage: $0 {start|stop|restart|status}" >&2; exit 2 ;;
esac