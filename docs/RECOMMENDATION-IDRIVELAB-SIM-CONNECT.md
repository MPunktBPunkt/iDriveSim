# Empfehlung — iDriveLab ↔ iDriveSim Verbindung (nach Merge Dez. 2026)

**Stand:** 12. Dezember 2026 (UTC 22:23–22:25 Inbox-Lauf, App **0.3.34**)  
**Auslöser:** Verbindungsversuch schlug auf **RFCOMM** fehl; **myBMW-Tunnel** im selben Fenster lieferte **176 Capabilities**.  
**Evidenz:** [lab-results-20261212-idrivelab-connect.md](lab-results-20261212-idrivelab-connect.md)  
**Repo-Stand Sim:** `main` @ `59d8670` (Laborbericht + diese Empfehlung); Feldtuning-Code/Doku ab `30d5094`. Gesamtstand: [lab-stand-2026-12-13.md](lab-stand-2026-12-13.md).

---

## 1. Diagnose (was wirklich passiert ist)

1. **Tunnel (`20261212-222327`):** TCP `127.0.0.1:4007` → Etch `rhmi_getCapabilities` → Antwort **identisch** zum Feldmuster (176 Keys, 0 Diff). **myBMW-Localhost-Proxy und iDriveLab 0.3.32+ Ping sind in Ordnung.**
2. **Simulator (`20261212-222437`):** `btAclUp=true`, aber **0 Socket-Bytes**, Session endet in **&lt; 1 s** mit `rfcomm=NOT_SEEN`. Das ist **Layer 0–1 (Bluetooth/SPP/Brücke)**, nicht SAS/RHMI/CDS.
3. **Simulator-Telemetrie:** `/api/diagnostics` zeigte um 22:24 **keine** neuen `bluez-bridge`-Ereignisse; letzte Bridge-Aktivität am Tag ~18:49 UTC. Der Web-Dienst lief, die **Pipe vom Telefon kam nicht an**.

**Wichtig:** Ein grüner **Tunnel**-Test ersetzt **keinen** Sim-RFCOMM-Test. Parität am Sim bleibt: Phone → BlueZ ch6 → Brücke :38306 → `listen`.

---

## 2. Operator-Runbook (vor jedem Sim-Lauf)

| Schritt | Aktion | Erwartung |
|---------|--------|-----------|
| A | Handy: **BMW 38304** = Status **Verbunden** | `connect_preflight.btAclUp=true` reicht nicht allein — RFCOMM muss folgen |
| B | CSR-Host (`192.168.178.108`): `systemctl is-active idrivesim-rfcomm-bridge` | `active` |
| C | `ssh root@192.168.178.108 /opt/idrivesim/bt_host_a2dp.sh start` | Kein „Protocol not available“ bei SPP; siehe [LAB-REAL-BT-ONEPLUS.md](LAB-REAL-BT-ONEPLUS.md) |
| D | Research-Host: `iDriveSim.Web` :38304, Real-BT an; TCP **38306** offen (SSH-Forward zur Brücke) | `listen` wartet auf BCL |
| E | **Kein** AAIdrive/MyBMW-Zugriff auf **denselben** RFCOMM ch6 während iDriveLab verbindet | Konkurrenz → leere Sessions |
| F | Nach Abbruch **5–10 s** Pause (Brücke `pipe_closed` / rearm) | Wiederholte Sofort-Versuche häufen Fehlerbilder (siehe Inbox 12.12. Abend) |

**Erfolgskriterium in der Inbox:** innerhalb von ~5 s `RFCOMM_OPEN` oder Bytes in `packets.bin`; Referenz-Sessions `20261211-143009`, `20261212-172335`, `20261212-094402`.

---

## 3. Empfehlungen an iDriveSim (Produkt / Engineering)

### P1 — Lab-Readiness sichtbar machen

- **API** (z. B. `GET /api/lab-readiness`): aggregiert `realBt`, letzter `rfcomm_flap` / `pipe_closed`, Zeitpunkt letzter `phone-menu-input`, optional SSH-Check „bridge active“ (read-only).
- **Diagnostics:** Bei ACL ohne Bytes **explizites** Ereignis `rfcomm-await-timeout` mit Peer-MAC — erleichtert Abgleich mit iDriveLab-Session-`startedAt` (heute: Stille zwischen 18:49 und 22:24).

### P2 — Analyzer / Agent-Workflow

- `scripts/analyze_idrivelab_session.py`: optional `--since` Abgleich mit letzter Diag-Zeile auf :38304 (Hinweis „Sim sah keine Pipe“ vs. „Parser-Bug“).
- [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md): Verweis auf dieses Dokument und `lab-results-20261212-idrivelab-connect.md` unter Fehlerbild § (erledigt im gleichen Commit).

### P3 — Strikter BCL vs. Labor-Komfort

- Für **Trainingsläufe** weiter `IDRIVESIM_STRICT_BCL=1` dokumentieren ([F20-FIELD-PARITY.md](F20-FIELD-PARITY.md)).
- Für **erste Verbindung nach BT-Aussetzer** Default tolerant lassen, bis Runbook Schritt B–C grün sind — sonst wirkt der Sim „kaputt“, obwohl nur die Brücke fehlt.

### P4 — Tunnel-Backlog (bewusst getrennt)

- **Nicht** als Workaround für fehlgeschlagenes RFCOMM: Etch-only-Listener für Ports 4004–4008 ([CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) § Backlog) ist **eigenes** Feature (AAIdrive-Accessory-Nachbau), ersetzt nicht BlueZ ch6.
- iDriveLab-Parität **P4-1** im App-Backlog bleibt Sim-seitig; Tunnel-Erfolg vom 12.12. rechtfertigt **keine** Verschiebung der Sim-RFCOMM-Priorität.

### P5 — iDriveLab (Hinweis ans Schwester-Repo)

- Status zeigt bereits `phase=FAULT` bei leerem RFCOMM; optional: UI-Text „Sim-Brücke: keine Bytes — A2DP/Bridge prüfen“ wenn `linkProfile=idrivesim` und `rfcomm=NOT_SEEN` in &lt;2 s. *(Kein iDriveSim-Code — nur Koordination.)*

---

## 4. Merge-Bewertung (anderer Agent)

Die auf `main` gelandeten Änderungen (Tunnel-Doku, Real-BT-Lab-Pfad, Session-Analyzer Watchdog, F20 SAS-Policy) **erklären** den neuen Transport **myBMW-Tunnel** und verbessern Feldtuning — sie **ändern nicht** die RFCOMM-Brückenlogik, die bei `222437` never engaged.

**Freigabe für den nächsten Sim-Versuch:** Runbook §2 grün, dann erneut `idrivesim`-Profil verbinden und Session **Senden**; bei Erfolg Diff gegen `vehicle-bmw`-Feldsessions für CDS/RHMI fortsetzen.

---

## 5. Referenzen

| Artefakt | Pfad |
|----------|------|
| Fehl-Session | `~/idrive-lab/inbox/session-20261212-222437/` |
| Tunnel-Session | `~/idrive-lab/inbox/session-20261212-222327/` |
| Status | `~/idrive-lab/inbox/status/status-20261212-222505Z.json` |
| Laborbericht | [lab-results-20261212-idrivelab-connect.md](lab-results-20261212-idrivelab-connect.md) |