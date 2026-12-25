# iDriveSim

**Experimental BMW HU / iDrive lab on Linux.**  
Evidence-first simulator: BlueZ RFCOMM → BCL → Etch/SAS → RHMI behavioral model → HU preview UI.  
Not a full NBT Evo emulator — bridge from closed Field RE to a minimal own RHMI client.

**Current cycle:** Field caps **ON** (default listen) → phone menu path → [F20 Sufficiency](docs/F20-RHMI-SUFFICIENCY.md)  
([FIELD-CAPS](docs/FIELD-CAPS.md) · [B3 Golden Trace](docs/B3-GOLDEN-TRACE.md)).

---

## Lab snapshot — 2026-11-21

| Layer | CSR `71:02` × OnePlus | Notes |
|-------|----------------------|--------|
| Eligibility | `BMW 38304` · CoD `0x340408` | Sole BMW alias on host |
| BCL | Active · WD soak 12 min Δ291 | No EOF |
| SAS | `Authenticated` | Observe: **`verify=VALID`** on real TouchCommand cert |
| AAIdrive UI | Flickers green ↔ grey | Expected until FIELD caps land |
| Media list | `am_reg=0` | Phone never enters FIELD registerApp wave |
| B3 Golden | Handle-23 Music NP spine | Trace / State / Behavioral modes landed |
| Music NP Spine | Dual-ESP **PASS** (`d4c1281`) | LAB CLOSED |
| Field caps | **176 flags / ~5306 B** (default) | Stops AAIdrive re-login storm; `--lab-caps` = old stub |
| Field CDS | **~50 properties** idle F20 snapshot (default) | [FIELD-CDS](docs/FIELD-CDS.md); `IDRIVESIM_CDS_PROFILE` / `--cds-profile` |
| iDriveLab inbox | Session-Analyse / CDS-Import | [IDRIVELAB-SESSION-INBOX](docs/IDRIVELAB-SESSION-INBOX.md); `IDRIVESIM_STRICT_BCL=1` optional |

**Preview without phone:** `curl -X POST http://host:38304/api/runtime/b3-demo` → AM apps + Halestorm Now Playing.

**Field Gate B CLOSED** · **Lab NP Spine CLOSED** (cache-hit DESCRIPTION; 92 KB upload timed out — LAB FACT).  
Next: one F20 sufficiency probe with synthetic PiDrive strings — [`docs/F20-RHMI-SUFFICIENCY.md`](docs/F20-RHMI-SUFFICIENCY.md).

Write-ups: [`docs/lab-results-2026-11-21-music-np-spine.md`](docs/lab-results-2026-11-21-music-np-spine.md) · [`docs/B3-GOLDEN-TRACE.md`](docs/B3-GOLDEN-TRACE.md) · [`docs/lab-results-2026-11-21-csr-observe.md`](docs/lab-results-2026-11-21-csr-observe.md) · [`docs/lab-stand-2026-12-13.md`](docs/lab-stand-2026-12-13.md) · [`docs/lab-results-20261212-idrivelab-connect.md`](docs/lab-results-20261212-idrivelab-connect.md) (Empfehlung: [`RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md`](docs/RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md))

**Phone capture → Sim tuning:** Android console [**iDriveLab**](https://github.com/MPunktBPunkt/iDriveLab) uploads session trees to `~/idrive-lab/inbox/` on the research host. Format, `linkProfile` (sim vs. F20), and agent workflow: [`docs/IDRIVELAB-SESSION-INBOX.md`](docs/IDRIVELAB-SESSION-INBOX.md). **ADB-Fähigkeiten am Lab-Handy (OnePlus 7T):** [`docs/LAB-PHONE-ADB-CAPABILITIES.md`](docs/LAB-PHONE-ADB-CAPABILITIES.md). **Lab Agent (Bond/RFCOMM vom Host):** [`docs/LAB-AGENT-PHONE.md`](docs/LAB-AGENT-PHONE.md) · `scripts/lab_agent_phone.sh`. **F20-näher konfigurieren** (SAS reject, rate-limit, BCL): [`docs/F20-FIELD-PARITY.md`](docs/F20-FIELD-PARITY.md). iDriveLab **myBMW-Tunnel** (localhost Etch, Ports 4004–8): [`docs/CONNECTED-LOCALHOST-TUNNEL.md`](docs/CONNECTED-LOCALHOST-TUNNEL.md) — Sim-Listener mit `IDRIVESIM_TCP_ETCH_TUNNEL=1` + `scripts/adb-tunnel-reverse.sh`; **RFCOMM direkt** bleibt der Pfad mit vollem BCL-Mitschnitt.

**Standbericht (13.12.2026):** [`docs/STAND-20261213-IDRIVELAB-SIM-LAB.md`](docs/STAND-20261213-IDRIVELAB-SIM-LAB.md)

**Verbesserungsplan (RHMI, Screen Mirroring, Tunnel, SAS):** [`docs/SIMULATION-IMPROVEMENT-PLAN.md`](docs/SIMULATION-IMPROVEMENT-PLAN.md)

**Implementierungsplan Basic RHMI (24.12. Feld → Sim, inkl. 7T-Betrieb):** [`docs/PLAN-BASIC-RHMI-PARITAET-20261225.md`](docs/PLAN-BASIC-RHMI-PARITAET-20261225.md)

---

## What works today

```
Phone ──RFCOMM ch6──► Host bridge ──TCP :38306──► idrivesim listen
                                              │
                         BCL handshake + watchdog
                                              │
                         Etch/SAS stub (AcceptAny | Observe | Strict)
                                              │
                         CDS VIN + RHMI/AM voids + HU preview :38304
```

- **BCL session** — INIT → HS → Active, watchdog echo
- **DEADBEEF-only** — diagnosed as BT eligibility (wrong alias/CoD), not missing protocol ([`docs/DEADBEEF_ELIGIBILITY.md`](docs/DEADBEEF_ELIGIBILITY.md))
- **Etch/SAS lab stub** — challenge → login → caps/create/CDS ([`docs/ETCH-SAS-STUB.md`](docs/ETCH-SAS-STUB.md))
- **SAS Observe/Verify** — pad + RSA-VERIFY without private key; real-phone **VALID** captured
- **B3 Golden Trace** — semantic Music NP spine (444–447 / 660·661 / 336·248), resource cache hits, AM≠Spotify
- **Music E2E SM v1** — AUTH→RHMI→Music Entry(336)→AV→PLAY→`AUDIO_TRANSPORT_UNKNOWN` ([contract](docs/F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md)); 248 separate playlist path
- **HU preview** — `http://host:38304/` Media/Radio, pairing dialog, FIELD overlays
- **Solo lab** — unit + TCP etch + eligibility + bt-analyzer RFCOMM phone

---

## Quick start

[Bluetooth-Diagnose im Debug-Tab](docs/BLUETOOTH-CAPTURE.md): Vor dem Verbinden die Aufnahme starten. Nach dem Stoppen zeigt `diagnose.md`, was am eigenen Adapter und an der HU-Brücke belegt ist.

[Eigene PiDrive-Menüs testen](docs/PIDRIVE-MENU.md): Zwei lokale Prozesse, editierbare JSON-Menüs und Bedienung über die HU-Vorschau, ohne Telefon. Für die davon getrennte Vorschau der von AAIdrive gesendeten Musikdaten: [Handy-Musik](docs/PHONE-MENU.md).

```bash
export DOTNET_ROOT="$HOME/.dotnet"; export PATH="$DOTNET_ROOT:$PATH"
dotnet build iDriveSim.sln -c Release
dotnet test  iDriveSim.sln -c Release
dotnet run --project src/iDriveSim.Cli -c Release -- doctor
dotnet run --project src/iDriveSim.Cli -c Release -- scenario bcl-handshake
```

### BlueZ (host bridge — LXC has no native HCI)

```bash
# deploy bridge unit on Proxmox host, then:
dotnet run --project src/iDriveSim.Cli -c Release -- listen --transport bluez

# CSR OnePlus Observe session (event logs on disk, not tmpfs):
export BT_ADAPTER=00:1A:7D:DA:71:02
dotnet run --project src/iDriveSim.Cli -c Release --no-build -- \
  listen --transport bluez --timeout 3600 \
  --sas-verify observe --log-dir "$PWD/.lab-logs/events-csr7102-observe"
```

Smokes & regression:

```bash
PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
bash scripts/lab_solo_regression.sh
LOG_DIR=/tmp/idrivesim-events bash scripts/lab_sas_verify_matrix.sh
```

Host: `192.168.178.108` · HU TCP `38306` · lab phone TCP `38307` · RFCOMM **ch 6**  
ch6 = iDriveSim bridge **xor** bt-analyzer `f20_sim` — never both.  
Der Stick wird über seine Bluetooth-Adresse erkannt. USB-Port und hci-Nummer ändern sich beim Umstecken: [`docs/USB-IDENTITY.md`](docs/USB-IDENTITY.md). In der Vorschau: Debug → Bluetooth-Hardware.  
Details: [`docs/bluez-host-bridge.md`](docs/bluez-host-bridge.md)

---

## Docs map

| Topic | Doc |
|-------|-----|
| What to test next | [`docs/NEXT_TESTS.md`](docs/NEXT_TESTS.md) |
| Etch / SAS / Observe | [`docs/ETCH-SAS-STUB.md`](docs/ETCH-SAS-STUB.md) |
| Wire numbers | [`docs/BT-PARAMETERS.md`](docs/BT-PARAMETERS.md) |
| USB port changes | [`docs/USB-IDENTITY.md`](docs/USB-IDENTITY.md) |
| Real BT + OnePlus lab | [`docs/LAB-REAL-BT-ONEPLUS.md`](docs/LAB-REAL-BT-ONEPLUS.md) |
| Lab Agent on phone | [`docs/LAB-AGENT-PHONE.md`](docs/LAB-AGENT-PHONE.md) |
| Eligibility / knock | [`docs/DEADBEEF_ELIGIBILITY.md`](docs/DEADBEEF_ELIGIBILITY.md) |
| HU UI / evidence | [`docs/ui-concept.md`](docs/ui-concept.md) · [`docs/ui-evidence.md`](docs/ui-evidence.md) |
| Lab JSON evidence | [`docs/lab/`](docs/lab/) |

---

## Open (honest)

1. **FIELD 5306-B capabilities** — stops re-login storm / AAIdrive flicker; enables `am_registerApp` path  
2. **ESP `7B:0A` A/B** vs CSR  
3. **Gate B** — F20 APP_AUTH credential *accept* (crypto verify already CLOSED)

Runtime APIs on **:38304** — `/api/state`, `/api/screens/current`, `/api/commands`, `/api/diagnostics`.
