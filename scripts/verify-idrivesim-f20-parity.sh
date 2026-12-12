#!/usr/bin/env bash
# Run iDriveSim F20 SAS parity unit tests (cert reject + rate-limit fixtures).
set -euo pipefail

SIM_ROOT="$(cd "$(dirname "$0")/.." && pwd)"

echo "dotnet test F20SasCertTests @ $SIM_ROOT" >&2
dotnet test "$SIM_ROOT/tests/iDriveSim.Bcl.Tests/iDriveSim.Bcl.Tests.csproj" \
  --filter "FullyQualifiedName~F20SasCertTests" \
  -v minimal

echo "OK — see $SIM_ROOT/docs/F20-FIELD-PARITY.md for lab env vars." >&2