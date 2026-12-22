# Bericht: iDriveSim-Parität aus iDriveLab + 7T-Sim-Lauf (2026-12-22)

**Auftrag:** CDS · RHMI · ETCH · SAS — Desk-Spec aus iDriveLab, Sim-Regression am OnePlus 7T (kein F20 in diesem Lauf).

| | |
|--|--|
| **Gerät** | OnePlus 7T (`HD1900`), USB-ADB `e095fdd8` |
| **Sim** | `idrivesim-web`, `IDRIVESIM_TCP_ETCH_TUNNEL=1`, Listener `127.0.0.1:4004–4008`, `adb reverse` |
| **SAS (Desk)** | `IDRIVESIM_F20_SAS_CERT_POLICY=off`, Challenge fix (Lab-Accept) |
| **APK** | `~/idrive-lab/dist/iDriveBasic-debug.apk` — **0.2.4 (46)** |
| **Script** | `iDriveLab/scripts/lab-basic-idrivesim-verify.sh` (`WAIT_SEC=55`) |

---

## Gesamtergebnis

| Bereich | Sim-Regression | Repo-Follow-up |
|---------|----------------|----------------|
| **ETCH / Tunnel Pfad B** | **PASS** | unverändert (P-T1) |
| **SAS** | **PASS** (`kit_merge_external_app_p7b`, login accepted) | Strict/Relogin für F20 weiterhin per `f20-field` + Env |
| **CDS** | **PASS** (22 Subscriptions, Live-Events) | `CdsFieldProfile` / lab CDS-Pfad |
| **RHMI Basic `basic-minimal`** | **PASS** live — `rhmi/ready`; **E10–E12** Menütipp + Layout ([accept 0.2.5](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261222-basic-7t-idrivesim-accept-025.md)) | **PASS** desk: `BasicRhmiParityTests` |
| **F20-Feldlauf** | *nicht gefahren* | Abweichungen unten dokumentiert |

---

## Phase 1 — Desk (iDriveLab als Spezifikation)

**Gelesen u. a.:** `DEVELOPER-RHMI-EXPERIMENTS.md`, `basic/RHMI-EVIDENCE.md`, `lab-results-20261217-basic-7t-idrivesim-tunnel.md`, `lab-results-20261221-basic-7t-idrivesim-0.2.4.md`, Protocol `EtchResultField` / `RhmiInstallation`.

**Kernfakten:**

- Basic und iDriveLab **LAB_MINIMAL** sind **zwei DESCRIPTION-Dateien** (933 B vs 930 B; MD5 `615d1bed…` vs `4a5f7cb8…`).
- `rhmi_checkResource` → Sim antwortet mit **BOOL** `true`/`false`; iDriveLab 0.2.3+ dekodiert BOOL und INT (`resultKind`) — kompatibel.
- `am_create` / `rhmi_create` → **INT**-Handle (Sim `BuildIntResult`) — passt zu Basic E2a.
- F20 RHMI: nicht autorisierte DESCRIPTION → `setResource failed.` (C-POST-RHMI-005); LAB_MINIMAL typisch **check miss** am Feld, nicht Music-B3-Cache-Hit.

---

## Phase 2 — Live 7T + Sim (2026-12-22)

Voraussetzungen erfüllt: `systemctl --user is-active idrivesim-web`, Ports 4004–4008, myBMW für `signChallenge`, Display-Wake vor Start.

| Kriterium | Status | Beleg (Logcat `ConnectionDiag`) |
|-----------|--------|----------------------------------|
| Tunnel `127.0.0.1:4004` | **PASS** | `tunnel/port_open` |
| SAS-Strategie | **PASS** | `sas/strategy kit_merge_external_app_p7b` |
| Login | **PASS** | `sas/login_result accepted` |
| Phase | **PASS** | `state/AUTHENTICATED` (~1 s nach CONNECTED) |
| CDS | **PASS** | `cds/subscribed {count=22}`, `cds/first_event engine.RPMSpeed` |

**Nicht geprüft im Automationslauf:** Tab **Menü** → Profil **basic-minimal** → **Menüeintrag anmelden** (UIAutomator scheiterte am Lockscreen).

Vergleichslauf: iDriveLab `docs/lab-results/lab-results-20261221-basic-7t-idrivesim-0.2.4.md` (gleiches Kriterium, WLAN-ADB).

---

## Phase 3 — idrivesim-Änderungen (umgesetzt)

| Änderung | Zweck |
|----------|--------|
| `RhmiPartnerDigests` | Kanonische MD5/SHA für LAB_MINIMAL vs Basic-minimal + App-Id `lab.idrive.basic.rhmi` |
| `RhmiResourcePolicy` | LAB_MINIMAL auch per SHA-256 in `Observed`; **Basic-minimal ausgeschlossen** (F20-Verhalten) |
| Fixture `fixtures/rhmi/apps/basic-minimal/description.xml` | Regression ohne APK-Asset |
| `BasicRhmiParityTests` | lab: MISS → setResource → initialize → zweiter Check HIT; f20-field: reject + Error 204 |
| `AmRegisterAppDecoder` | `lab.idrive.basic` / „iDrive Basic“ in Media/Radio nach `am_registerApp` |
| `TcpEtchTunnelHostedService` + `ServiceCollectionExtensions` | Pfad B projiziert AM/RHMI und sendet `am_onAppEvent` auch bei `IDRIVESIM_REAL_BT=1` |
| Lab-Katalog / `lab_peers.json` | Peer-Label **OnePlus 7T** (MAC weiter `IDRIVESIM_PEER_ONEPLUS`) |

Nach Deploy: `dotnet build -c Release`, `systemctl --user restart idrivesim-web` (am 2026-12-22 ausgeführt).

---

## Sim vs F20 (für spätere Feldläufe)

| Szenario | Sim (`lab`, Tunnel) | F20 / `f20-field` |
|----------|---------------------|-------------------|
| Basic DESCRIPTION `615d1bed…` | `checkResource` miss → Upload **OK** | Upload **reject** (Digest ∉ Observed) |
| LAB_MINIMAL `4a5f7cb8…` | miss → Upload **OK** (lab tolerant) | Feld: check **miss**, Upload am HU **fail** (0.4.10) |
| `f20-field` + LAB_MINIMAL `setResource` auf Sim | noch **accept** wenn Digest ∈ `Observed` | — (bewusste Sim-Toleranz vs HU) |

**Offen:** LAB_MINIMAL-Upload unter `f20-field` optional verschärfen; E13 `rhmi_onActionEvent`/`ack` am 7T archivieren.
**Erledigt (iDriveLab):** E4 F20 `checkResource` ([22.12.](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261222-f20-basic-0.2.4-checkresource.md)); 7T E10–E12 ([accept 0.2.5](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261222-basic-7t-idrivesim-accept-025.md)).

---

## Wiederholung

```bash
export ADB_SERIAL=e095fdd8
adb shell input keyevent WAKEUP
cd /path/to/idrivelab
./scripts/lab-basic-idrivesim-verify.sh
dotnet test /path/to/idrivesim/tests/iDriveSim.Parity.Tests -c Release --filter BasicRhmiParityTests
```