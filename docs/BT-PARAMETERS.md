# F20 Bluetooth parameters (canonical for iDriveSim)

**Sources (normative):**
[pidrive `HU-Technical-Facts.md`](https://github.com/MPunktBPunkt/pidrive/blob/main/docs/fahrzeug/HU-Technical-Facts.md)
§10.3–10.6 ·
[`HU-PARAMETER-MATRIX.md`](https://github.com/MPunktBPunkt/pidrive/blob/main/docs/fahrzeug/HU-PARAMETER-MATRIX.md) §2.7 ·
[`iDriveBt.md`](https://github.com/MPunktBPunkt/pidrive/blob/main/docs/fahrzeug/iDriveBt.md) ·
local clones `../pidrive/docs/fahrzeug/` ·
bt-analyzer `DEEP_FORENSIC_ETCH_SAS_20261116.md` + `STATE_MACHINE_CURRENT.md`.

**claim_level:** mirrored MEASURED / LAB FACT — do not invent values here.

## Identity / Eligibility (DEADBEEF gate)

| Parameter | Value | Note |
|-----------|-------|------|
| Local name / alias | `BMW 38304` | one adapter only |
| Class of Device | `0x340408` | Computer CoD → knock-only. Pin by adapter address, not by hci index or USB port ([`USB-IDENTITY.md`](USB-IDENTITY.md)) |
| SPP UUID | `00001101-0000-1000-8000-00805f9b34fb` | first record = ch 6 |
| RFCOMM channel | **6** (failover **10** after DM) | not ch 5 (`deca-fade` = Apple iAP2) |
| A2DP | connected to HU adapter | eligibility hint |
| HFP | preferably off on lab HU | PipeWire AG causes CHLD loops |

Wrong eligibility → phone sends only 56-B DEADBEEF knock, never `INIT 12345678`.
See `DEADBEEF_ELIGIBILITY.md`.

## SDP / Profiles (HU)

| Profile | Value |
|---------|-------|
| A2DP | Sink 1.3 — SBC (bitpool 2..53), AAC offered, MPEG |
| AVRCP | CT **1.5**, features `0x004d` (browse yes, cover/absVol no) |
| HFP | HF 1.6 |
| RFCOMM | 1 MAP · 2 HFP · 5 iAP2 · **6–10 SPP** · 11 OPP |
| Chip / EIR | TI BT 4.0 · Alps PnP · **LE Host OFF** |
| RFCOMM MTU | HU→Phone **667** · Phone→HU **666** |

## BCL (Control Plane)

| Step | Wire |
|------|------|
| INIT | `12 34 56 78` |
| HANDSHAKE | v**5** / iid=**14** / buf=`0x4000` |
| SELECTPROTO | SP2 or SP4 |
| KNOCK | 56 B — **no** `DATAACK(56)` on real F20 |
| OPEN 5001 | Watchdog; ping `13 37 13 37` ~2.5 s; echo RTT p50 ~160 ms |
| OPEN 4004 | Etch; outer `DATAACK(8)` only — no body on OPEN |
| DATAACK rule | `8 + payload_len` for acknowledged frames (not KNOCK) |
| Reply ports | HU Etch DATA uses **`(phone_src, 4004)`** (Pair invariant) |

## Etch / SAS (after OPEN 4004)

| RPC | Hash | Reply |
|-----|------|-------|
| `sas_certificate` | `0x304ba8bb` | `_result_sas_certificate` `0x9c6372b8` + **16 B** challenge |
| `sas_login` | `0x7e002a4d` | `_result_sas_login` `0xa6b0ffca` VOID (~44 B wrapped) |
| `rhmi_getCapabilities` | `0x06688121` | `_result_…` `0x19481364` (field plen **5306**) |

Envelope: `DEADBEEF \| u32BE(len) \| Etch body`. Lab stub accepts any cert/login
(no RSA). Field APP_AUTH is a separate gate — see bt-analyzer
`GATE_APP_AUTH_ACCEPTANCE_20261118.md`.

## iDriveSim mapping

| Layer | Status |
|-------|--------|
| Eligibility ops | `DEADBEEF_ELIGIBILITY.md` + BlueZ bridge |
| BCL Active + WD | `BclSessionHandler` |
| Etch/SAS MVP stub | `EtchSasStub` (`f20_full`: silent OPEN → challenge → login → caps) |
| SAS pad / RSA-VERIFY | `SasPad` + `SasVerify` (Observe/Strict; AcceptAny default) |
| Full RHMI/CDS/resources | not yet — see `NEXT_TESTS.md` P2 |
