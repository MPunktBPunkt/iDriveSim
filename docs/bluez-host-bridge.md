# BlueZ host bridge

## Why

Unprivileged LXC (`DebianCursor` @ `192.168.178.187`) cannot open `AF_BLUETOOTH`
(`EAFNOSUPPORT` — Bluetooth is not netns-aware). Installing `bluez` inside the CT
does **not** yield a working `bluetoothd` management interface.

BlueZ runs on the Proxmox host:

| Item | Value |
|------|-------|
| Host | `192.168.178.108` (`root@` via existing SSH key) |
| HU adapter (CSR lab) | `00:1A:7D:DA:71:02` — sole alias `BMW 38304` |
| Other adapters | Intel `C0:B8:83:…` **powered off** during phone tests; ESP **not** as second BMW |
| Preview / Real BT | CT `192.168.178.187` → SSH + `-L 38306` to host (see [`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md)) |
| **A2DP on host** | Required for Android “connected”; `scripts/bt_host_a2dp.sh` → `/opt/idrivesim/` |
| RFCOMM channel | `6` (F20 BCL, MEASURED) |
| TCP bridge port (HU) | `38306` (localhost on host; SSH `-L` from LXC) |
| Phone TCP port (lab) | `38307` — fake phone / smoke; real RFCOMM still accepted |

This matches the sibling pattern in `bt-analyzer/docs/HOST_BT.md`.

The CSR stick is selected by BD_ADDR (`BT_ADAPTER`), not by `hciN` or `/dev/bus/usb/N/N`. Those change when the dongle moves to another port. Scan and re-pin from the preview Debug tab, or `scripts/bt_host_identity.py` on the host. Rule: [`USB-IDENTITY.md`](USB-IDENTITY.md).

## Commands

```bash
dotnet run --project src/iDriveSim.Cli -c Release -- bluez deploy
dotnet run --project src/iDriveSim.Cli -c Release -- bluez status
dotnet run --project src/iDriveSim.Cli -c Release -- doctor
```

## Safety

- **CSR** `00:1A:7D:DA:71:02` is the only `BMW 38304` for OnePlus / AAIdrive tests.
- Do **not** power Intel as a second discoverable HU; do not run ESP `hci_tcp_bridge` with BMW alias.
- LXC passthrough is **serial only** (`ttyACM*`) — not the CSR stick ([`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md)).
- Bridge binds `127.0.0.1:38306` (HU) and `127.0.0.1:38307` (lab phone) on the host only.
- Smoke: `scripts/smoke_rfcomm_bcl.sh` (phone-TCP). Real phones still use RFCOMM ch 6.
- **RFCOMM ch6 xor:** `idrivesim-rfcomm-bridge` **or** bt-analyzer `bcl_dummy_hu_agent … f20_sim` — never both.
- Only **one** powered adapter may use alias `BMW 38304`. Do not enable `idrivesim-csr.conf` for phone tests (second BMW).
- Avoid `pkill -f PATTERN` over SSH when `PATTERN` appears in the remote command line — it kills the session. Prefer PID kill helpers in `scripts/lab_host_lib.sh`.

## Lab scripts (solo / cross-repo)

```bash
bash scripts/lab_switch_to_idrivesim.sh          # roles + bridge on .87
bash scripts/lab_eligibility_hold.sh             # 60s alias/CoD hold
PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh    # TCP fake phone
bash scripts/lab_btaz_phone_rfcomm.sh            # bt-analyzer phone @ PhoneUSB → HU ch6
bash scripts/lab_solo_regression.sh              # unit + switch + TCP + eligibility + RFCOMM
LOG_ROOT=/tmp/idrivesim-events bash scripts/lab_sas_verify_matrix.sh
# signed VALID: SAS_SIGNED=1 SAS_VERIFY=observe|strict PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
```

Event logs (`--log-dir`): `DIR/<runId>/{meta.json,session,bcl,etch,sas,transport}.jsonl` — UTC ISO `ts` per event.

**Evidence 2026-11-20:** bt-analyzer `phone --full-client --mybmw-sim` from PhoneUSB → iDriveSim HU
reached `AUTHENTICATED` / `RUNTIME_ACTIVE` / WD echoes; HU `BclReady`/`Active`. Session id
`LAB_IDRIVESIM_PHONE_20261120`. Sibling switch notes: `bt-analyzer/docs/analysis/LAB_IDRIVESIM_SWITCH_20261119.md`.
SAS matrix **6/6** (AcceptAny/Observe/Strict ± `SAS_SIGNED` TCP + RFCOMM Observe); signed path → `verify=VALID`.

## Phone / AAIdrive (DEADBEEF-only)

If the phone sends only the 56-B `DEADBEEF` knock and never INIT, that is an
**eligibility** problem (alias/CoD/A2DP/unique BMW name), not a missing RHMI
FSM. Checklist and green-session evidence: `docs/DEADBEEF_ELIGIBILITY.md`.
