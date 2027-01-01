#!/usr/bin/env bash
# Minimal iDriveSim for iDrive Basic desk (7T): TCP Etch tunnel only, no Real-BT / HU preview UI.
#
# Typical RAM: ~30–80 MiB for iDriveSim.Web (vs. Gradle daemon ~1 GiB if you build APK in parallel).
#
# Usage:
#   ./scripts/run-web-tunnel-lite.sh          # foreground
#   ./scripts/run-web-tunnel-lite.sh --systemd-user   # restart user unit with lite env
#
# Phone: ADB_SERIAL=… ./scripts/adb-tunnel-reverse.sh  (honours IDRIVESIM_TCP_ETCH_PORTS)
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP_DIR="$ROOT/src/iDriveSim.Web/bin/Release/net8.0"
BIN="$APP_DIR/iDriveSim.Web"
DLL="$APP_DIR/iDriveSim.Web.dll"

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"

export IDRIVESIM_REAL_BT=0
export IDRIVESIM_TCP_ETCH_TUNNEL=1
export IDRIVESIM_TCP_ETCH_PORTS="${IDRIVESIM_TCP_ETCH_PORTS:-4004,4005,4006,4007,4008}"
export IDRIVESIM_TCP_ETCH_BIND=127.0.0.1
export IDRIVESIM_ENABLE_WEB_UI=0
export IDRIVESIM_F20_MUSIC_SPINE="${IDRIVESIM_F20_MUSIC_SPINE:-0}"
export ASPNETCORE_URLS=http://127.0.0.1:38304
# Optional cap for tight VMs (4 GiB): uncomment next line
# export DOTNET_GCHeapHardLimit=0x10000000

if [[ "${1:-}" == "--systemd-user" ]]; then
  UNIT_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/idrivesim-web.service.d"
  mkdir -p "$UNIT_DIR"
  cat >"$UNIT_DIR/lite-tunnel.conf" <<EOF
[Service]
Environment=IDRIVESIM_REAL_BT=0
Environment=IDRIVESIM_TCP_ETCH_TUNNEL=1
Environment=IDRIVESIM_TCP_ETCH_PORTS=4004,4007
Environment=IDRIVESIM_TCP_ETCH_BIND=127.0.0.1
Environment=IDRIVESIM_ENABLE_WEB_UI=0
Environment=IDRIVESIM_F20_MUSIC_SPINE=0
Environment=ASPNETCORE_URLS=http://127.0.0.1:38304
ExecStart=
ExecStart=$ROOT/src/iDriveSim.Web/bin/Release/net8.0/iDriveSim.Web
EOF
  systemctl --user daemon-reload
  systemctl --user restart idrivesim-web.service
  echo "idrivesim-web restarted (lite drop-in: $UNIT_DIR/lite-tunnel.conf)"
  systemctl --user show idrivesim-web.service -p ActiveState,MainPID,MemoryCurrent --value
  exit 0
fi

if [[ ! -f "$DLL" ]]; then
  echo "Building Release once: $DLL" >&2
  dotnet build "$ROOT/src/iDriveSim.Web/iDriveSim.Web.csproj" -c Release --no-restore 2>/dev/null \
    || dotnet build "$ROOT/src/iDriveSim.Web/iDriveSim.Web.csproj" -c Release
fi

echo "Lite tunnel: REAL_BT=0 WEB_UI=0 ports=$IDRIVESIM_TCP_ETCH_PORTS bind=$IDRIVESIM_TCP_ETCH_BIND"
if [[ -x "$BIN" ]]; then
  exec "$BIN"
else
  exec "$DOTNET_ROOT/dotnet" exec "$DLL"
fi