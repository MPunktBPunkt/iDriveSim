#!/usr/bin/env bash
# P0: Alias/CoD stay BMW 38304 / 0x340408 for HOLD_S seconds; exactly one BMW.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=lab_host_lib.sh
source "$ROOT/scripts/lab_host_lib.sh"
HOLD_S="${HOLD_S:-60}"
OUT="${OUT:-/tmp/idrivesim-eligibility-hold.json}"

# Re-pin CoD before hold — BlueZ/pipewire often flips hci2 to 0x4c0104 (A2DP).
lab_ssh "hciconfig hci2 class ${HU_COD:-0x340408} >/dev/null 2>&1 || true"
scp -q -o BatchMode=yes "$ROOT/scripts/_eligibility_hold_remote.py" "$BT_HOST_SSH:/tmp/_eligibility_hold_remote.py"
lab_ssh "python3 /tmp/_eligibility_hold_remote.py --hold $HOLD_S --out $OUT"
scp -q -o BatchMode=yes "$BT_HOST_SSH:$OUT" "$OUT"
python3 -c "import json,sys; r=json.load(open(sys.argv[1]))['result']; print(json.dumps(r,indent=2)); raise SystemExit(0 if r['ok'] else 2)" "$OUT"
echo "eligibility: OK (${HOLD_S}s)"
