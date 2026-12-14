# Standbericht — iDriveLab / iDriveSim Labor (13. Dezember 2026)

**Erstellt:** 2026-12-13 (Europe/Berlin)  
**Gültigkeit:** Research-Host Debian, OnePlus 12 (CPH2581), CSR-Adapter **BMW 38304** `00:1A:7D:DA:71:02`  
**Git (zum Bericht):** iDriveLab `623dbd4` · iDriveSim `5ea7ffb` (jeweils `origin/main`)

---

## 1. Executive Summary

| Bereich | Stand |
|---------|--------|
| **iDriveLab** | **0.3.34** (versionCode 37) — myBMW-Tunnel, Etch-Ping, AAIdrive-Parität P1–P3 (AM Int-Map, CDS subscribe, RHMI-Shell minimal) |
| **myBMW-Tunnel (Feld-Proxy)** | **Funktionsfähig** — Inbox `20261212-222327`: 176 Capabilities, 0 Diff zu Feldmuster |
| **iDriveSim RFCOMM** | **Letzter Versuch fehlgeschlagen** — Inbox `20261212-222437`: ACL ok, **0 B** Socket, keine Bridge-Aktivität zum Zeitpunkt |
| **Sim-Merge (Dez. 2026)** | Tunnel-Doku + Real-BT-Lab + F20 SAS-Policy + Analyzer-Watchdog auf `main`; **kein** Protokoll-Regression für den RFCOMM-Pfad |
| **Blocker Sim** | Betrieb: BlueZ-Brücke / A2DP auf CSR-Host, „verbunden“ nicht nur „gekoppelt“, kein AAIdrive auf ch6 |

**APK (lokal, nicht in Git):** `~/idrive-lab/dist/iDriveLab-debug.apk` (Build 12.12.2026).  
**HU-Vorschau:** `http://192.168.178.187:38304/` (Web-Dienst erreichbar).

---

## 2. Repositories & Dokumentation

### iDriveLab (`MPunktBPunkt/iDriveLab`)

| Thema | Referenz |
|-------|----------|
| AAIdrive-Tiefenanalyse | `docs/AAIDRIVE-DEEP-ANALYSIS.md` |
| Paritäts-Backlog | `docs/AAIDRIVE-PARITY-BACKLOG.md` |
| F20 / Tunnel / RFCOMM | `docs/F20-FIRST-DRIVE.md` |
| Verbindungsversuch 12.12. | `docs/lab-results-20261212-222437.md` |
| **Dieser Bericht (Kurz)** | `docs/STAND-20261213-LAB.md` |

### iDriveSim (`MPunktBPunkt/iDriveSim`)

| Thema | Referenz |
|-------|----------|
| Inbox-Runbook | `docs/IDRIVELAB-SESSION-INBOX.md` |
| Tunnel vs. Sim | `docs/CONNECTED-LOCALHOST-TUNNEL.md` |
| Laborauswertung 12.12. | `docs/lab-results-20261212-idrivelab-connect.md` |
| **Empfehlung / Runbook** | `docs/RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md` |
| F20-Parität | `docs/F20-FIELD-PARITY.md` |
| **Dieser Bericht (voll)** | `docs/STAND-20261213-IDRIVELAB-SIM-LAB.md` |

### Inbox (Research-Host)

- Pfad: `~/idrive-lab/inbox/session-<YYYYMMDD-HHMMSS>/`
- Status: `~/idrive-lab/inbox/status/status-*Z.json`
- Analyzer: `python3 ~/projects/idrivesim/scripts/analyze_idrivelab_session.py <session-dir> --compare-caps`

---

## 3. Architektur (zwei Transporte)

```
┌─────────────────────────────────────────────────────────────┐
│  myBMW-Tunnel (AAIdrive-Pfad)                               │
│  Phone TCP 127.0.0.1:4004–4008 → rohes Etch, kein BCL in Lab│
│  SAS weiter über myBMW-OEM                                   │
└─────────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────────┐
│  iDriveSim (Forschungspfad)                                 │
│  Phone RFCOMM ch6 → BlueZ CSR → Brücke :38306 → listen/BCL  │
│  Etch/SAS/RHMI/CDS gegen Simulator-Stubs (FIELD caps/CDS)   │
└─────────────────────────────────────────────────────────────┘
```

Gegen **iDriveSim** immer **RFCOMM direkt**. Ein grüner Tunnel-Test ersetzt keinen Sim-Lauf.

---

## 4. Nachweis 12. Dezember 2026 (22:23–22:25 UTC)

| Session | Transport | Ergebnis |
|---------|-----------|----------|
| `20261212-222327` | myBMW `127.0.0.1:4007` | `TCP_TUNNEL_OPEN`, `tunnel_etch_ping`, `_result_rhmi_getCapabilities` **176** Einträge |
| `20261212-222437` | Sim MAC `00:1A:7D:DA:71:02` | 2 Events, `packets.bin` **0**, `rfcomm=NOT_SEEN`, Phase **FAULT**, &lt;1 s |

**Status-Snapshot:** `status-20261212-222505Z.json` — `link.phase=FAULT`, `btAclUp=true`, `bclHandshake=false`.

**Server:** `/api/diagnostics` ohne neue `bluez-bridge`-Zeilen um 22:24 UTC (letzte Bridge-Aktivität am Tag ~18:49 UTC). Schluss: **Pipe kam am Sim nicht an** — Layer BT/SPP/Brücke, nicht Etch-Parser.

**Referenz grüner Sim-Läufe (selber Tag):** `20261212-172335`, `20261212-094402`, `20261212-141225`; Golden `20261211-143009`.

**Abend-Muster 12.12.:** Viele Sessions 18:48–19:57 mit identischem `rfcomm=NOT_SEEN` — wiederholte Versuche ohne stabile Brücke/A2DP.

---

## 5. iDriveLab 0.3.34 — Implementierungsstand

| Paket | Inhalt |
|-------|--------|
| **P0 Transport** | myBMW-Tunnel, Etch-Ping, CarProber-Wire-Priorität am Tunnel |
| **P1 AM** | `am_create` Blob, `am_addAppEventHandler`, `am_registerApp` Int-Map + Icon |
| **P2 CDS** | `ident`, `cds_addPropertyChangedEventHandler`, Probe `registerIdents` |
| **P3 RHMI** | Minimal-Shell (`rhmi_create` / `initialize` / kleines DESCRIPTION-XML) |
| **Offen P0** | Feld-PKCS#7 HU-Akzeptanz (`sas-bundle.p7b` / Mensch+Inbox) |
| **Offen P3+** | TEXTDB/IMAGEDB, voller RHMI-Runtime |
| **Offen P4** | iDriveSim Etch-only Tunnel-Listener — siehe [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md) §P3 |
| **Offen RHMI/Mirror** | IMAGEDATA-Decoder, Map-Spine, Web-Live-Frame — dort §P1–P2 |

Details: iDriveLab `docs/AAIDRIVE-PARITY-BACKLOG.md`.

---

## 6. iDriveSim — Merge & Laborfähigkeit

Recent `main`:

- `30d5094` — Tunnel-Doku (Etch-Ping, CDS nach AUTHENTICATED)
- `cdddc37` — Connected-Localhost-Tunnel, Real-BT-Lab-Pfad
- `75baa2d` — F20 SAS cert reject + rate-limit
- `a0a3823` — Session-Analyzer BCL-Watchdog via `protocol.port`
- `59d8670` — Dokumentation Sim-Verbindungsversuch + **RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md**

**Simulator-Defaults (unverändert relevant):** FIELD caps 176 / ~5306 B, FIELD CDS-Profil, optional `IDRIVESIM_STRICT_BCL=1`, F20 SAS policies per `F20-FIELD-PARITY.md`.

**Empfohlene Sim-Produktnacharbeit (aus Empfehlung):** `GET /api/lab-readiness`, Diag-Ereignis bei ACL ohne RFCOMM-Bytes, Analyzer-Abgleich mit Diag-Zeitstempel.

---

## 7. Operator-Checkliste (nächster Sim-Versuch)

1. Android: **BMW 38304 verbunden** (nicht nur gekoppelt).
2. `192.168.178.108`: `systemctl is-active idrivesim-rfcomm-bridge` → `active`.
3. `/opt/idrivesim/bt_host_a2dp.sh start` auf CSR-Host.
4. Research-Host: `iDriveSim.Web` :38304, Forward :38306 zur Brücke.
5. iDriveLab: RFCOMM Kanal 6, **kein** paralleles AAIdrive auf ch6.
6. Nach Fehler 5–10 s Pause, erneut verbinden.
7. Erfolg: `packets.bin` &gt; 0, `HANDSHAKE`/BCL in Analyzer — Session **Senden** nach `~/idrive-lab/inbox/`.

Vollständig: [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md).

---

## 8. Offene Arbeit (priorisiert)

| Prio | Aufgabe | Repo |
|------|---------|------|
| **1** | Sim-RFCOMM grün nach Runbook; erneute Session mit SAS → Menü → CDS | Betrieb + Inbox |
| **2** | Feld SAS PKCS#7 (P0-4) am F20 oder Tunnel mit AUTHENTICATED | iDriveLab + Mensch |
| **3** | `api/lab-readiness` + RFCOMM-Timeout-Diag | iDriveSim |
| **4** | CDS-Live-UI (P2-4), RHMI TEXTDB/IMAGEDB | iDriveLab |
| **5** | Etch-only Listener Ports 4004–8 (Accessory-Nachbau) | iDriveSim P4-1 |

---

## 9. Änderungshistorie dieses Berichts

| Datum | Inhalt |
|-------|--------|
| 2026-12-13 | Erstfassung nach Inbox-Lauf 12.12.; Standbericht `5ea7ffb` / iDriveLab `623dbd4` |