# Plan: HU-Abweichungen schließen (iDriveSim ↔ F20 / myBMW)

**Nachtrag 17.12.2026:** Die Arbeitspakete ab §4 dokumentieren den ursprünglichen
Plan. Aktuelle Konfiguration, Evidenz und Grenzen: [Feldprofil](F20-FIELD-PARITY.md)
und [CDS](FIELD-CDS.md). `lab` bleibt Standard. `f20-field` wurde offline gegen
zwei normalisierte Tunnel-Mitschnitte und ein berichtsbasiertes RHMI-Szenario geprüft.

**Stand:** 15. Dezember 2026  
**Zweck:** Nach der **letzten Laborauswertung** festhalten, wo der Simulator sich noch von einer **echten F20-HU** (und vom **myBMW-Tunnel-Pfad**) unterscheidet, welche **Artefakte** aus iDriveLab und **AAIdrive labdbg** dafür dienen, und was in **iDriveSim** eingebaut werden muss.

**Ergänzt:** [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md) (Roadmap RHMI/Mirror), [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) (Tunnel-Architektur), [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md) (SAS/BCL-Env).

---

## 1. Ausgangslage — letzte Auswertungen

### 1.1 Vergleichspaket 15.12.2026 (7T, CSR-Sim)

| Artefakt | Pfad auf Research-Host |
|----------|-------------------------|
| **Vergleichsbündel** | `~/idrive-lab/inbox/comparison-sim-aaidrive-idrivelab-20261215-0705/` |
| **iDriveLab am Sim** | `session-20261214-233433` (App **0.3.39**, `linkProfile=idrivesim`, ch6) |
| **AAIdrive labdbg Ingest** | `aaidrive-lab-20261215-0705-sim-ref/` — **flach**: nur Kontext + `sas-wire`-Journal, **kein** `remoting-journal.jsonl` (kein Car-Etch am Sim ohne aktive SAS-Sitzung) |

**Befund `session-20261214-233433`:**

- Transport **grün** bis BCL: INIT, Phone/HU-HANDSHAKE, SELECT_PROTO, OPEN **5001**, OPEN **4004**, Watchdog-Ping-Pong (~4 min).
- **Kein Etch:** 0× `sas_*` / `rhmi_*` / `cds_*` in `events.jsonl`; `cds.jsonl` leer; `packets.bin` ~3,5 KiB (nur BCL).
- Session `complete`, aber fachlich nur **„verbunden, nicht angemeldet“** (README im Vergleichspaket: kein **Anmelden** in diesem Lauf).

**Referenz „voller Sim-Lauf“** (weiterhin maßgeblich für Etch-Parität): `session-20261211-143009` (0.3.10) — SAS, 176 Capabilities (Diff **0**), CDS 31 Properties, `am_create` / `am_registerApp`, 4× `rhmi_setData`; **kein** `rhmi_create` / `initialize` / `setResource` in dieser Session.

### 1.2 F20-Feldtag 14.12.2026 (Referenz „echte HU“)

Auswertung: iDriveLab `docs/lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md`  
Inbox: `aaidrive-lab-20261214-150421` (+ kumulatives Journal in `151108`), `session-20261214-150721`, `session-20261214-151452`.

| Pfad | Transport | Ergebnis |
|------|-----------|----------|
| **AAIdrive labdbg** | myBMW **`127.0.0.1:4007`** | SAS + Login OK; **176** Cap-Keys (F20, ID6L, 800×480); Music-RHMI (`rhmi_create`, `initialize`, `setResourceCached`, viele `setData`); `am_*`; CDS/GPS; `rhmi_onHmiEvent` |
| **iDriveLab V1** | RFCOMM ch10 direkt | BCL bis OPEN 4004, dann nur Watchdog — **`missing_sas_app_p7b`** |
| **iDriveLab V2** | Tunnel **4007** | Nur **Tunnel-Ping** `rhmi_getCapabilities` → HU **`param handle is invalid.`** (ohne vorheriges SAS — erwartbar am F20) |

**myBMW-Tunnel am echten Auto** (12.12. Desk): `session-20261212-222327` — Ping gegen **OEM-Proxy**, 176 Caps, 0 Diff; **kein** Ersatz für RFCOMM gegen **iDriveSim**.

### 1.3 M1 iDriveSim (14.12., Code auf `main`)

Bereits umgesetzt (Details: Workspace-Memory / [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md) §P0–P1): `RhmiResourceCache`, `IMAGEDATA`-Decode, Web **`/api/rhmi/live-frame`**, **`POST /api/lab/inject-frame`**, `IDRIVESIM_RHMI_STRICT_MODELS`.  
Das schließt **nicht** die transport- und OEM-spezifischen Lücken unten.

---

## 2. Zwei HU-Pfade — was der Sim heute abdeckt

```text
Pfad A — RFCOMM direkt (iDriveLab ↔ iDriveSim)     [TEILWEISE PARITÄT]
  Phone ──ch6/10──► BlueZ-Brücke :38306 ──► BclSessionRunner ──► EtchSasStub

Pfad B — myBMW-Tunnel (AAIdrive / iDriveLab Tunnel) [SIMULATOR FEHLT]
  OEM hält RFCOMM+BCL; Phone ──TCP 127.0.0.1:4004–8──► rohes Etch ──► OEM ──► HU
```

| Schicht | Pfad A am Sim | Pfad B am F20 | Pfad B am Sim |
|---------|---------------|---------------|---------------|
| RFCOMM / ACL | ✓ CSR `00:1A:7D:DA:71:02` | ✓ F20 MAC, oft ch **10** | N/A (OEM) |
| BCL (HS, OPEN 5001/4004, WD) | ✓, optional `STRICT_BCL` | ✓ | In OEM |
| Etch SAS/RHMI/CDS | ✓ gleicher Stub | ✓ | **Kein** `127.0.0.1:4007`-Listener |
| `ACTION_CAR_ACCESSORY_ATTACHED` | ✗ | ✓ MyBMW | ✗ |
| Security `signChallenge` | Sim: AcceptAny / observed | MyBMW OEM | Nicht nachgebaut |

**Kernaussage:** Ohne **Etch-only-TCP-Tunnel** (mindestens Desk-Variante mit `adb reverse`) kann iDriveLab **MYBMW_TUNNEL** den Simulator **nicht** wie die F20 über Port **4007** ansprechen. RFCOMM bleibt der einzige voll trainierte Weg.

---

## 3. Abweichungsmatrix — Sim vs. F20 (evidence-first)

Legende: **OK** = in erfolgreicher Sim-Session oder Fixture belegt; **Lücke** = fehlt oder nur Music-Spine; **Policy** = absichtlich anders (kein BMW-PKI).

### 3.1 Transport & Session

| Thema | Sim (Referenz 143009 / 233433) | F20 (AAIdrive 150421) | Einbau / Datenquelle |
|-------|--------------------------------|------------------------|----------------------|
| Kanal | ch **6**, optional Listener 10 | ch **10** beobachtet | `BT_FALLBACK_10=1`; Laborabnahme offen |
| BCL v5, Instanz 14, WD 5001 | Echo, optional verzögert | RTT p50 159,5 ms | 2,5-s-Ping nicht als HU-Timer belegt |
| Etch nur nach OPEN 4004 | OK mit `STRICT_BCL` | OK | Env + Tests |
| **TCP-Tunnel 4007** | umgesetzt, separat aktivierbar | OK via MyBMW | `IDRIVESIM_TCP_ETCH_TUNNEL=1` |
| Session ohne Anmelden | 233433: nur WD | — | Operator + `lab-readiness` |

### 3.2 SAS / Authenticated Gate

| Thema | Sim | F20 | Einbau / Datenquelle |
|-------|-----|-----|----------------------|
| `sas_certificate` → 16 B Challenge | OK (`AcceptAny`) | OK (6774 B Merge-Wire) | `aaidrive-lab-*/sas-wire/*.p7b` |
| Untrusted OEM-Bundle → Reject + Rate-Limit | OK (`observed`) | OK (Inbox 11.12.) | `fixtures/f20_sas/` |
| **`authorized_wire`** (nur Merge-Klasse grün) | vorhanden | AAIdrive-Pfad | `F20SasCertPolicyOptions` |
| Etch-RPC ohne SAS (`rhmi_getCapabilities`) | Gate im Feldprofil | **param handle invalid** | `EtchRequireSasOptions` / `HuProfile` |
| PKCS#7-Merge auf Phone | iDriveLab-Thema | Kit CMS | Vergleich Größen 6177/6774/8001 B aus `sas-wire` |

### 3.3 Capabilities & CDS

| Thema | Sim | F20 | Einbau / Datenquelle |
|-------|-----|-----|----------------------|
| `rhmi_getCapabilities` 176 Keys, ~5306 B | OK (Diff 0) | OK (F20/ID6L in Values) | `field_capabilities.json`; Tunnel-Ping 222327 |
| Cap-**Werte** F20 vs. FIELD-B3 | B3 enthält F20, ID6L, 800×480 | F20, 800×480 | `FieldCapabilities` |
| CDS Register-Probe | 264 Idents, davon 84 OPEN | 180 RESPONSE am 16.12. | `import_idrivelab_cds_catalog.py` |
| **`navigation.currentPositionDetailedInfo` → error:401** | vorhanden | OK beobachtet | `cds_field.json` |
| `cds_onPropertyChangedEvent` Live | optional wiederholte Snapshots | ~85 Events im F20-Journal | keine synthetische Fahrt |

### 3.4 Application Manager & RHMI

| Methode / Verhalten | Sim (143009) | F20 (AAIdrive) | Einbau / Datenquelle |
|---------------------|--------------|----------------|----------------------|
| `am_create` / `am_registerApp` | 1× (Music-Spine) | 2× Musik | Timing-Welle **§4.4 P-R2** |
| `am_addAppEventHandler` | vorhanden, AM-Start nach Bedienaktion | 2× | `075256` |
| `rhmi_create` / `rhmi_initialize` | Nicht in 143009 | Ja | iDriveLab P3-Shell + **§4.4 P-R1** |
| `rhmi_setResource` / `setResourceCached` | Music DESCRIPTION | DESCRIPTION + IMAGEDB + TEXTDB (~92+162 KiB) | `aaidrive-lab-*/rhmi/` → `fixtures/rhmi/apps/` |
| `rhmi_setData` | 4× (Modelle 444–447) | 38× | Decoder-Modelle aus Journal extrahieren |
| `rhmi_onHmiEvent` (inkl. `kind=map`) | kein Versand | 4× HU→Phone | **§4.4 P-R3** (nicht Mirror!) |
| `rhmi_onActionEvent` / `rhmi_ackActionEvent` | Code vorhanden; wenig Wire-Beweis | Aus B3 replay | iDriveLab-Session mit Toolbar-Taps |
| **IMAGEDATA / Screen Mirror** | Decode + Web-Preview (M1) | nomap-APK: **kein** Journal; gmap offen | Feld: gmap-labdbg; Sim: `inject-frame` |
| `rhmi_getState` / `setState` / `setProperty` | Lücke | Aus DESCRIPTION | **§4.4 P-R4** |
| Map-Spine (separates `rhmi_create`) | Lücke | Map-App separat | **SIMULATION-IMPROVEMENT-PLAN** P1.5 |

### 3.5 Audio / Nebenpfade

| Thema | Sim | F20 | Einbau |
|-------|-----|-----|--------|
| `av_*` (Music) | Behavioral Spine | Teil der Music-Welle | Konfigurierbare Grant/Deny |
| `api.ipaThirdParty` / connectedapp hello | oft `etch_unhandled` | nach CDS | Void-OK-Stub (**optional**) |
| Echter Media-Ton | ✗ | ✓ | bewusst außerhalb Sim |

---

## 4. Arbeitspakete (priorisiert, iDriveSim)

Reihenfolge: zuerst **messbare Lücken** schließen, die iDriveLab **0.3.39+** und AAIdrive-Journals direkt feeden; Tunnel parallel vorbereiten.

### 4.1 P-T — myBMW-Tunnel-Simulation (`127.0.0.1:4007` / 4004–8)

| ID | Maßnahme | Akzeptanz |
|----|----------|-----------|
| **P-T1** | **Etch-only TCP-Listener** … | **Erledigt 15.12.2026** — `TcpEtchTunnelHostedService`, Env `IDRIVESIM_TCP_ETCH_TUNNEL` |
| **P-T2** | **ADB reverse** … | **Erledigt** — `scripts/adb-tunnel-reverse.sh`, Doku [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) §4.1 |
| **P-T3** | Session-/Diag-Tag `transport=tcp_etch_tunnel` vs `rfcomm_bcl`; Analyzer-Flag „tunnel ohne BCL erwartet“ | `analyze_idrivelab_session.py` |
| **P-T4** | (später) Accessory-Intent-Simulator oder Test-APK für `ACTION_CAR_ACCESSORY_ATTACHED` + `EXTRA_PORT` | iDriveLab „Über Ankündigung“ ohne MyBMW |

**Nicht verwechseln:** TCP **38306/38307** = BlueZ-Brücke mit **BCL** — das ist **nicht** der MyBMW-Proxy-Socket auf dem Handy.

### 4.2 P-S — SAS näher am F20-Entscheidungsbaum

| ID | Maßnahme | Datenquelle |
|----|----------|-------------|
| **P-S1** | Policy **`authorized_wire`**: PKCS#7 mit SHA/Größe aus Referenz **6774 B** → Challenge; andere Größen → observed reject | `aaidrive-lab-20261214-150421/sas-wire/` |
| **P-S2** | Konfig. **„Etch geblockt bis AUTHENTICATED“** (F20-Verhalten für Tunnel-Ping): `rhmi_*` / `cds_*` ohne Login → `param handle is invalid` | `session-20261214-151452`, F20-Feldbericht |
| **P-S3** | `GET /api/lab-readiness` + Matrix der SAS/BCL/RHMI-Env-Flags | [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md) |

### 4.3 P-C — CDS dynamisch & Fehlerbilder

| ID | Maßnahme | Datenquelle |
|----|----------|-------------|
| **P-C1** | Property **`navigation.currentPositionDetailedInfo`** mit `error:401` | F20 `remoting-journal.jsonl` |
| **P-C2** | GPS-Snapshot + periodische `cds_onPropertyChangedEvent` (z. B. 1 Hz throttled) | F20 Journal + Inbox 143009 Werte |
| **P-C3** | `import_idrivelab_cds.py` in CI: neue Sim-Session → `cds_idle_sport.json` Diff | `session-*` nach vollem Anmelden |

### 4.4 P-R — RHMI-Tiefe (über Music-Spine hinaus)

| ID | Maßnahme | Datenquelle |
|----|----------|-------------|
| **P-R1** | Volle Kette für **iDriveLab minimal shell**: `rhmi_create` → `checkResource` / `setResourceCached` → `initialize` → `setData` auf TEXT- **und** Bildmodell | `fixtures/rhmi/apps/idrivelab-minimal/` + AAIdrive `rhmi/` |
| **P-R2** | **AM-Welle** Reihenfolge + Doppel-Register wie F20-Musik | `remoting-journal.jsonl` Timestamps |
| **P-R3** | `rhmi_onHmiEvent` für nicht-Music-Handles / `kind=map` Widgets | F20 Journal |
| **P-R4** | `rhmi_setProperty`, `getState`/`setState` für Sichtbarkeit/Seiten | DESCRIPTION-XML aus Uploads |
| **P-R5** | Skript **`import_rhmi_resources.py`** (Hashes/Größen aus Inbox, Bytes lokal) | `aaidrive-lab-*/rhmi/`, `session-*/rhmi/` |

### 4.5 P-W — Werkzeuge & Regression

| ID | Maßnahme |
|----|----------|
| **P-W1** | Analyzer: Spalten `setResource` MB, `imagedata_count`, max frame bytes, `transport` |
| **P-W2** | Diff-Tool: AAIdrive `remoting-journal.jsonl` ↔ iDriveLab `events.jsonl` (normalisierte Methodennamen) sobald Sim-Session wieder SAS+Menü hat |
| **P-W3** | Golden-Inbox in `verify-idrivesim-f20-parity.sh`: mindestens `143009` + künftige `complete` 0.3.39 mit Etch |

---

## 5. Nutzung der Lab-Daten (konkret)

| Quelle | Pfad | Verwendung im Sim-Plan |
|--------|------|-------------------------|
| **iDriveLab Inbox** | `~/idrive-lab/inbox/session-*/` | BCL-Wire (`packets.bin`), Etch-Namen (`events.jsonl`), Caps/CDS JSON |
| **Vergleichsbündel** | `comparison-sim-aaidrive-idrivelab-20261215-0705/` | A/B Sim vs. flaches AAIdrive-Ingest; Regression nach Deploy |
| **AAIdrive labdbg** | `aaidrive-lab-20261214-150421/` | **Gold-Standard** RPC-Menge, SAS-Wire, RHMI-Ressourcenbytes |
| **AAIdrive am Sim (leer)** | `aaidrive-lab-20261215-0705-sim-ref/` | Zeigt: ohne Anmelden/Car-Etch kein `remoting-journal` — Operator-Hinweis |
| **Feldbericht** | iDriveLab `lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md` | Negativtests Tunnel-Ping, SAS-Material |
| **B3 / Gate B** | `fixtures/b3_gateb_20261121/` | `rhmi_onActionEvent`, Music-`setData` |

**Workflow nach Implementierung:**

1. Sim deployen + Env (z. B. `observed` + optional `authorized_wire`).
2. iDriveLab: **RFCOMM** → **Anmelden** → Menü/CDS → **Senden**; optional **Tunnel** nach P-T2.
3. AAIdrive labdbg: am selben Tag **Lab-Diagnose senden** (mit Etch).
4. `analyze_idrivelab_session.py` + neues Journal-Diff (P-W2).

---

## 6. Empfohlene Reihenfolge (nächste 4–6 Wochen)

```mermaid
flowchart TD
  OP[Operator: Sim-Session mit Anmelden]
  PT[P-T Tunnel Listener + adb reverse]
  PS[P-S SAS authorized + auth gate]
  PR[P-R RHMI Shell + AAIdrive Fixtures]
  PW[P-W Analyzer + Golden Inbox]

  OP --> PR
  PT --> PS
  PS --> PR
  PR --> PW
```

| Phase | Fokus | Erfolg sichtbar in |
|-------|-------|---------------------|
| **1** | Voller iDriveLab-Lauf am Sim (nicht nur WD wie 233433) | Neue `session-*` mit `sas_login`, `cds.jsonl` ≠ leer |
| **2** | **P-T1–T3** | iDriveLab Tunnel gegen Sim, Caps ohne MyBMW |
| **3** | **P-S1–S2** + **P-C1** | Tunnel-Ping-Verhalten wie F20; CDS 401 reproduzierbar |
| **4** | **P-R1–R5** + M1 Mirror | iDriveLab P3-Shell + Preview; Diff zu `150421` schrumpft |

---

## 7. Abnahme „Sim gut genug für Desk ohne F20“

Mindestkriterien (erweitert [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md) §5):

- [ ] iDriveLab `linkProfile=idrivesim`, `complete`, Etch **nach** Anmelden (nicht nur 233433-Watchdog).
- [ ] **Optional:** Tunnel `127.0.0.1:4007` gegen Sim mit identischer Cap-Antwort wie RFCOMM.
- [ ] SAS-Policies dokumentiert: `AcceptAny`, `observed`, `authorized_wire`.
- [ ] Fremdes DESCRIPTION (iDriveLab) + Music-Ressourcen aus AAIdrive-Fixtures ohne kritische `etch_unhandled` in der AAIdrive-Kernliste.
- [ ] Inbox-Analyzer ohne Regression zu `143009` (Caps, CDS-Idents).

---

## 8. Verweise

| Dokument | Inhalt |
|----------|--------|
| [STAND-20261213-IDRIVELAB-SIM-LAB.md](STAND-20261213-IDRIVELAB-SIM-LAB.md) | Architektur zwei Transporte |
| [lab-results-20261212-idrivelab-connect.md](lab-results-20261212-idrivelab-connect.md) | Tunnel OK am OEM, RFCOMM-Ops |
| iDriveLab [lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md) | F20-Referenztag |
| iDriveLab [SIMULATOR-TUNING-BACKLOG.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/SIMULATOR-TUNING-BACKLOG.md) | **App-seitige** Items (SAS deploy, UI) |

*Bei Widerspruch gilt die neueste Inbox-Session auf dem Research-Host.*