# Lab results — 2026-11-20 CSR / AAIdrive

**HU:** `00:1A:7D:DA:71:02` (`BMW 38304`, CoD `0x340408`)  
**Phone:** OnePlus (AAIdrive UI green)  
**Listen log:** `/tmp/idrivesim-listen-csr7102.log`  
**Eval JSON:** `/tmp/idrivesim-lab-eval-20261120.json`

## Proposed battery (executed)

| # | Test | Result |
|---|------|--------|
| 1 | `dotnet test -c Release` (full solution) | **78 passed / 0 failed** (later +2 Etch counter tests) |
| 2 | CSR eligibility — sole `BMW 38304` on `71:02`, CoD `0x340408` | **OK** after CoD re-pin (`bluetoothctl show`) |
| 3 | Live BCL session health | **OK** — Active + `auth=Authenticated` |
| 4 | 60 s WD soak on live session | **OK** — `wd_echo` 393→418 (Δ25), `eof_delta=0` |
| 5 | AAIdrive media-app wire registration (`am_registerApp` / `rhmi_setData`) | **Not observed** — `am_reg=0`, `setData=0` throughout |

## Analysis

### What works

- Real-phone green path on **CSR** (not only `.37:96`): SPP → INIT → HS → BCL Active → Etch Authenticated → AAIdrive UI green.
- Preview/HuRuntime Phase-4 slice: Media/Radio lab + AAIdrive FIELD overlay toggle, Mobile Geräte, BT pairing dialog stub, FM stations, home tiles, Kommunikation.
- Etch stub counters: `am_reg=` / `setData=` / `am_create=` / `unhandled=` / `app_hints=` on `etch_tx`.

### Media-app list (why HU preview is not RHMI-driven)

**FIELD (bt-analyzer `DEEP_FORENSIC_RHMI_SCREENMIRROR_20261117`):** After one `sas_login`, AAIdrive sends an **`am_registerApp` wave** (Alexa, Readout, Bluetooth, **YouTube**, Screen-Mirror addon, …) with large frames (≈1–3 KiB). `rhmi_setData` carries model updates / mirror JPEGs.

**LAB (this CSR session):** JSONL/`etch_tx` show a **SAS re-login storm** (`login`/`caps` hundreds) + CDS property churn + `rhmi_getCapabilities`, but **`am_reg=0` / `setData=0`**. So the phone never enters the FIELD registerApp wave against our stub (or uses hashes we do not map — now counted as `unhandled`).

Manual `AaidriveConnected` remains a **FIELD UI stub** of the end-state Media/Radio list, not wire→`HuRuntime`.

### Open follow-ups

1. Capture while forcing a clean reconnect; watch `am_create` then `am_reg` (instrumented).
2. If `unhandled` rises with media toggles → add hashes / decode `appId`.
3. Map `am_registerApp` payloads → `HuRuntime` Media/Radio sources.
4. Longer soak (10–15 min); ESP/`7B:0A` A/B; SAS Observe on OnePlus cert.

**Update 2026-11-21:** §4 mostly closed — Observe `verify=VALID` + 12 min soak OK;
flicker confirmed as caps-size gap. See [`lab-results-2026-11-21-csr-observe.md`](lab-results-2026-11-21-csr-observe.md).
