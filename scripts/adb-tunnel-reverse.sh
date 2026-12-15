#!/usr/bin/env bash
# Forward phone localhost myBMW proxy ports to iDriveSim TCP Etch listener on this host.
# Requires: IDRIVESIM_TCP_ETCH_TUNNEL=1 on idrivesim-web / listen, device USB or adb WiFi.
set -euo pipefail

PORTS="${IDRIVESIM_TCP_ETCH_PORTS:-4004,4005,4006,4007,4008}"
SERIAL="${ADB_SERIAL:-}"

adb_cmd() {
  if [[ -n "$SERIAL" ]]; then
    adb -s "$SERIAL" "$@"
  else
    adb "$@"
  fi
}

if ! adb_cmd get-state >/dev/null 2>&1; then
  echo "adb: no device (set ADB_SERIAL if needed)" >&2
  exit 1
fi

IFS=',' read -ra PORT_ARR <<< "$PORTS"
for p in "${PORT_ARR[@]}"; do
  p="$(echo "$p" | tr -d ' ')"
  [[ -z "$p" ]] && continue
  adb_cmd reverse "tcp:${p}" "tcp:${p}"
  echo "adb reverse tcp:${p} tcp:${p}"
done

echo "Start iDriveSim with IDRIVESIM_TCP_ETCH_TUNNEL=1, then iDriveLab myBMW-Tunnel / scan 4004-4008."