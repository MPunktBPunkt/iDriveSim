# iDriveSim

Evidence-driven experimental iDrive / BMW HU simulator (Linux/BlueZ MVP). **Not** a full NBT Evo emulator.

## Status

- Core HU state machine, BCL framer/session, in-memory + replay transports: working
- BlueZ RFCOMM/SDP: host bridge + `listen --transport bluez` (LXC has no native BlueZ)
- Phone DEADBEEF-without-INIT („!“): **eligibility gate** — see `docs/DEADBEEF_ELIGIBILITY.md`
- Etch/SAS lab stub (`f20_full`): OPEN silent → challenge → login → caps/create — `docs/ETCH-SAS-STUB.md`
- SAS Observe/Verify: `SasPad` + `SasVerify` (Strict optional; no private key) — same doc
- BT parameter mirror from pidrive: `docs/BT-PARAMETERS.md`
- HU lab preview at `http://…:38304/` (`media.sources`); photos in `Pictures/`; docs in `docs/ui-*.md`
- Runtime API (port **38304**): `/api/state`, `/api/screens/current`, `/api/commands`, `/api/diagnostics`

## Bluetooth

Native BlueZ does **not** work inside this LXC. Use the Proxmox host bridge:

```bash
dotnet run --project src/iDriveSim.Cli -c Release -- bluez deploy
dotnet run --project src/iDriveSim.Cli -c Release -- listen --transport bluez
# lab smoke (fake phone over host TCP 38307):
bash scripts/smoke_rfcomm_bcl.sh
# solo regression (unit + switch + TCP + eligibility + bt-analyzer RFCOMM phone):
bash scripts/lab_solo_regression.sh
# SAS Observe/Strict + signed VALID + multi-file event logs:
LOG_DIR=/tmp/idrivesim-events bash scripts/lab_sas_verify_matrix.sh
# signed TCP only: SAS_SIGNED=1 SAS_VERIFY=observe|strict PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
```

See `docs/bluez-host-bridge.md`. Host: `192.168.178.108`, RFCOMM ch 6, HU TCP `38306`, lab phone TCP `38307`.
ch6 = iDriveSim bridge **xor** bt-analyzer `f20_sim` — never both.
Event logs: `listen --log-dir DIR --sas-verify observe|strict|accept-any` → `DIR/<run>/{sas,etch,bcl,session,transport}.jsonl`.

## Quick start

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
dotnet build iDriveSim.sln -c Release
dotnet run --project src/iDriveSim.Cli -c Release -- doctor
dotnet run --project src/iDriveSim.Cli -c Release -- scenario bcl-handshake
dotnet test iDriveSim.sln -c Release
```

## Environment

Primary runtime today: Debian LXC `DebianCursor` at `192.168.178.187` (no dedicated Proxmox VM created — host API unavailable).

See `docs/` for inventory, protocol analysis, license decision, UI/port notes,
UI architecture baseline (`ui-concept.md`, `implementation-plan.md`, …),
DEADBEEF eligibility (`DEADBEEF_ELIGIBILITY.md`), BT parameters (`BT-PARAMETERS.md`),
Etch/SAS stub (`ETCH-SAS-STUB.md`), and `NEXT_TESTS.md`.
