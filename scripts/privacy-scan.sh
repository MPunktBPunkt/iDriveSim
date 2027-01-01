#!/usr/bin/env bash
# Scan tracked text and Pictures for common PII leaks (EXIF GPS, VIN, MAC, lab PINs).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
fail=0

check() {
  local label="$1"
  shift
  if "$@" >/tmp/privacy-scan.out 2>/dev/null && [[ -s /tmp/privacy-scan.out ]]; then
    echo "FAIL: $label"
    head -20 /tmp/privacy-scan.out
    fail=1
  fi
}

# GPS EXIF in Pictures
if command -v exiftool >/dev/null 2>&1; then
  if exiftool -r -n -if '$GPSLatitude' -p '$directory/$filename' Pictures/ 2>/dev/null | grep -q .; then
    echo "FAIL: GPS EXIF in Pictures/"
    exiftool -r -n -if '$GPSLatitude' -p '$directory/$filename' Pictures/ 2>/dev/null | head -20
    fail=1
  fi
fi

# VIN pattern (17-char, excluding documented synthetic test VIN)
check "unexpected VIN" rg -n --glob '!scripts/privacy-scan.sh' -P 'WBA[A-HJ-NPR-Z0-9]{14}' -- . \
  | rg -v 'WBATESTSIM0000001' || true

# Bluetooth MAC literals in lab docs (USB identity / eligibility docs use public fixture MACs)
if rg -n -P '([0-9A-F]{2}:){5}[0-9A-F]{2}' docs/LAB-PHONE-ADB-CAPABILITIES.md docs/PLAN-BASIC-RHMI-PARITAET-20261225.md fixtures/bmw 2>/dev/null \
  | rg -v 'AA:BB:CC:DD:EE:FF' | grep -q .; then
  echo "FAIL: Bluetooth MAC in lab docs"
  rg -n -P '([0-9A-F]{2}:){5}[0-9A-F]{2}' docs/LAB-PHONE-ADB-CAPABILITIES.md docs/PLAN-BASIC-RHMI-PARITAET-20261225.md fixtures/bmw 2>/dev/null \
    | rg -v 'AA:BB:CC:DD:EE:FF' | head -20
  fail=1
fi

# Hardcoded lab device PIN assignments (env-only policy)
check "hardcoded LAB_DEVICE_PIN" rg -n 'LAB_DEVICE_PIN=[0-9]+' docs scripts || true

if [[ "$fail" -ne 0 ]]; then
  echo "privacy-scan: findings above — fix before merge"
  exit 1
fi

echo "privacy-scan: OK"
exit 0