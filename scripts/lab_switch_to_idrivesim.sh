#!/usr/bin/env bash
# Switch .108 host into iDriveSim mode: one BMW on .87, bridge owns RFCOMM ch6.
# Never run parallel with bcl_dummy_hu_agent f20_sim.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=lab_host_lib.sh
source "$ROOT/scripts/lab_host_lib.sh"

echo "lab: switching host to iDriveSim (HU=$BT_ADAPTER ch=$BT_CHANNEL)"
lab_ensure_idrivesim_roles
echo "lab: OK — bridge active, single BMW alias expected on $BT_ADAPTER"
echo "lab: to run Dummy HU lab instead: stop idrivesim-rfcomm-bridge, move idrivesim-hu.conf → .d.off/, BMW only on .131"
