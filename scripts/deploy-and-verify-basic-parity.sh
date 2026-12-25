#!/usr/bin/env bash
# M5 desk deploy: build Release, restart user idrivesim-web (if present), run verify-idrivesim-f20-parity.sh
set -euo pipefail

SIM_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$SIM_ROOT"

dotnet build -c Release

if systemctl --user list-unit-files idrivesim-web.service >/dev/null 2>&1; then
  systemctl --user restart idrivesim-web.service
  systemctl --user is-active idrivesim-web.service
  ss -tln | grep -E '127\.0\.0\.1:(4004|4005|4006|4007|4008) ' || {
    echo "warn: TCP Etch ports not listening — set IDRIVESIM_TCP_ETCH_TUNNEL=1 in idrivesim-web.service" >&2
  }
else
  echo "skip: no idrivesim-web.service (desk tests only)" >&2
fi

"$SIM_ROOT/scripts/verify-idrivesim-f20-parity.sh"