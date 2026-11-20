# Lab results — 2026-11-20 CSR / AAIdrive

**HU:** `00:1A:7D:DA:71:02` (`BMW 38304`, CoD `0x340408`)  
**Phone:** OnePlus (AAIdrive UI green)  
**Listen log:** `/tmp/idrivesim-listen-csr7102.log`  
**Eval JSON:** `/tmp/idrivesim-lab-eval-20261120.json`

## Proposed battery (executed)

| # | Test | Result |
|---|------|--------|
| 1 | `dotnet test -c Release` (full solution) | **78 passed / 0 failed** (Core 26, Bcl 38, Transport 4, Web 6, Integration 4) |
| 2 | CSR eligibility — sole `BMW 38304` on `71:02`, CoD `0x340408` | **OK** after CoD re-pin (`bluetoothctl show`) |
| 3 | Live BCL session health | **OK** — Active + `auth=Authenticated` |
| 4 | 60 s WD soak on live session | **OK** — `wd_echo` 393→418 (Δ25), `eof_delta=0` |
| 5 | AAIdrive media-app wire registration (`am_registerApp` / `rhmi_setData`) | **Not observed** — `am_reg=0`, `setData=0` throughout |

## Analysis

### What works

- Real-phone green path on **CSR** (not only `.37:96`): SPP → INIT → HS → BCL Active → Etch Authenticated → AAIdrive UI green.
- Preview/HuRuntime Phase-4 slice: Media/Radio lab + AAIdrive FIELD overlay toggle, Mobile Geräte, BT pairing dialog stub, FM stations, home tiles, Kommunikation.
- Etch stub counters now expose `am_reg=` / `setData=` / `app_hints=` on `etch_tx` for future captures.

### What does **not** work yet

- **AAIdrive media list → HU catalog:** Phone’s enabled media apps (Screen Mirroring / Spotify / YouTube / …) are **not** parsed from the wire. Live session showed **zero** `am_registerApp` / `rhmi_setData` while CDS/SAS/capabilities dominated. Lab `AaidriveConnected` remains a **manual FIELD stub**, not RHMI-driven.
- Hex previews in console logs are too short for payload forensics; use `--log-dir` JSONL + counters for the next capture when toggling AAIdrive media checkboxes.

### Open follow-ups

1. Capture while toggling AAIdrive media list → confirm whether other Etch hashes carry the catalog.
2. Map registered apps into `HuRuntime` Media/Radio sources (replace manual `AaidriveConnected`).
3. Longer soak (10–15 min) on CSR; ESP/`7B:0A` A/B still open.
4. SAS Observe/`verify=` against OnePlus wire cert (P2b §14).
