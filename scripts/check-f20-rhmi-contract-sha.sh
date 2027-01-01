#!/usr/bin/env bash
# Verify both repos share the same f20-rhmi-contract.json (when present).
set -euo pipefail
SIM="$(cd "$(dirname "$0")/.." && pwd)"
LAB="${IDRIVELAB_ROOT:-$SIM/../idrivelab}"
f1="$LAB/fixtures/f20/f20-rhmi-contract.json"
f2="$SIM/fixtures/f20/f20-rhmi-contract.json"
if [[ ! -f "$f1" || ! -f "$f2" ]]; then
  echo "missing contract: lab=$([[ -f $f1 ]] && echo ok || echo MISSING) sim=$([[ -f $f2 ]] && echo ok || echo MISSING)" >&2
  exit 1
fi
h1=$(sha256sum "$f1" | awk '{print $1}')
h2=$(sha256sum "$f2" | awk '{print $1}')
if [[ "$h1" != "$h2" ]]; then
  echo "SHA mismatch lab=$h1 sim=$h2" >&2
  exit 1
fi
echo "OK sha256=$h1"