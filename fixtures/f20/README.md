# F20 RHMI fixtures

## `f20-rhmi-contract.json` (required for V / contract tests)

Place the AAIdrive-derived contract here (178 actions, 2026-12-30 capture). Both **iDriveLab** and **iDriveSim** must hold **identical** bytes.

```bash
sha256sum fixtures/f20/f20-rhmi-contract.json
# Compare with iDriveLab copy and scripts/check-f20-rhmi-contract-sha.sh
```