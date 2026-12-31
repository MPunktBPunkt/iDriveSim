#!/usr/bin/env bash
# Desk regression for iDrive Basic RHMI parity on iDriveSim (M2b–M4).
#
# Covers: F20 SAS fixtures, Basic RHMI lab/f20 profiles, ID5 golden traces (runs #34/#36),
# M2b/M3 Bcl tests. 7T phone scripts live in iDriveLab: lab-basic-parity-m5.sh
#
# Env: IDRIVESIM_ROOT overrides repo path (idrivelab wrapper sets this).
set -euo pipefail

SIM_ROOT="$(cd "$(dirname "$0")/.." && pwd)"

run() {
  echo ">> $*" >&2
  "$@"
}

run dotnet test "$SIM_ROOT/tests/iDriveSim.Bcl.Tests/iDriveSim.Bcl.Tests.csproj" -c Release \
  --filter "FullyQualifiedName~F20SasCertTests" -v minimal

run dotnet test "$SIM_ROOT/tests/iDriveSim.Bcl.Tests/iDriveSim.Bcl.Tests.csproj" -c Release \
  --filter "FullyQualifiedName~RhmiM2b|FullyQualifiedName~RhmiM3|FullyQualifiedName~BasicId5" -v minimal

run dotnet test "$SIM_ROOT/tests/iDriveSim.Parity.Tests/iDriveSim.Parity.Tests.csproj" -c Release \
  --filter "FullyQualifiedName~BasicRhmiParityTests|FullyQualifiedName~BasicId5GoldenTraceTests" -v minimal

run dotnet test "$SIM_ROOT/tests/iDriveSim.Parity.Tests/iDriveSim.Parity.Tests.csproj" -c Release \
  --filter "FullyQualifiedName~GoldenTraceTests.Field_contract" -v minimal

echo "OK — iDriveSim F20/Basic parity desk suite passed." >&2
echo "See $SIM_ROOT/docs/PLAN-BASIC-RHMI-PARITAET-20261225.md and F20-FIELD-PARITY.md" >&2