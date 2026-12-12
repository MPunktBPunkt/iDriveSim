# Laborstand — iDriveLab 0.3.34 Sim-Verbindungsversuch (12. Dezember 2026)

**Zeitfenster (UTC):** 22:23–22:25  
**App:** iDriveLab **0.3.34** (versionCode 37), OnePlus CPH2581, SDK 36  
**Inbox:** `~/idrive-lab/inbox/`  
**Status-Snapshot:** `status-20261212-222505Z.json`  
**Analyzer:**

```bash
python3 scripts/analyze_idrivelab_session.py ~/idrive-lab/inbox/session-20261212-222437 --compare-caps
python3 scripts/analyze_idrivelab_session.py ~/idrive-lab/inbox/session-20261212-222327 --compare-caps
```

Keine Zertifikate oder Roh-PKCS#7 in diesem Bericht.

---

## Kurzfassung

| Session | Transport | Ergebnis |
|---------|-----------|----------|
| **`20261212-222327`** | **myBMW-Tunnel** `127.0.0.1:4007` | **Etch-Ping OK:** `rhmi_getCapabilities` → **176** Einträge, `packets.bin` 5336 B, Diff zu `field_capabilities.json` **0** Abweichungen. **Kein BCL** (erwartet für Tunnel). |
| **`20261212-222437`** | **RFCOMM → iDriveSim** `BMW 38304` / `00:1A:7D:DA:71:02` | **Fehlgeschlagen:** nur `connect_preflight` + lokales `BLUETOOTH_CONNECTED`; **`packets.bin` 0 B**; `rfcomm=NOT_SEEN`, Phase **FAULT**, Sessiondauer **&lt; 1 s**. |

**Bewertung:** Der Tunnel-Lauf beweist, dass **myBMW-Proxy + Etch + Feld-Capabilities** auf dem Telefon funktionieren. Der Sim-Lauf scheiterte **vor** BCL/SAS/Etch — typisches Fehlerbild „ACL ja, SPP nein“ ([IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md) § Fehlerbild). Das ist **kein** Regression der Stubs nach dem Merge (`30d5094` dokumentiert nur den Tunnel-Pfad; Sim-Stack unverändert).

---

## Session `20261212-222437` (iDriveSim RFCOMM)

| Feld | Wert |
|------|------|
| `linkProfile` | `idrivesim` |
| `headUnit.evidence` | `SIMULATOR` |
| Peer | BMW 38304 · `00:1A:7D:DA:71:02` |
| `manifest.state` | `complete` |
| `startedAt` / `endedAt` | 22:24:37.96Z → 22:24:38.85Z |
| Events | 2 (`LAB_DIAG connect_preflight`, `BLUETOOTH_CONNECTED`) |
| `connect_preflight` | `btAclUp=true`, `viaChannel=true` |
| SAS / Etch | nicht gestartet (`authPhase=IDLE`, `bclHandshake=false`) |

**Referenz (grün, selber Tag):** `20261212-172335` (111 Events, RFCOMM+BCL+Etch), `20261212-141225` / `20261212-094402` (176 Capabilities am Sim).

**Abend-Häufung:** Zwischen ca. 18:48 und 19:57 UTC liefen viele Sessions mit demselben Muster (`rfcomm=NOT_SEEN`, 2–6 Events) — siehe `status-20261212-222505Z.json` → `sessions[]`. Das spricht für **instabile BT-/Brücken-Schicht**, nicht für einen einmaligen App-Bug.

---

## Session `20261212-222327` (myBMW-Tunnel)

| Feld | Wert |
|------|------|
| `linkProfile` | `vehicle-bmw` (Metadata; Peer ist **localhost**, kein F20-MAC) |
| Transport | `TCP_TUNNEL_OPEN`, `tunnel_etch_ping` |
| Capabilities | 176, `bodyLength=5298`, evidence `OBSERVED` |
| BCL | absichtlich nicht vorhanden |

Gegen **iDriveSim** weiter **RFCOMM direkt** nutzen — Tunnel ist AAIdrive/myBMW-Pfad, siehe [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md).

---

## Server-Log / Diagnose (Research-Host `.187`)

| Quelle | Befund (Hinweis Zeitzonen) |
|--------|----------------------------|
| `journalctl -u idrivesim-web.service` | um **22:23–22:25 UTC** keine Einträge |
| `journalctl --user -u idrivesim-web.service` | um **23:22–23:23 Ortszeit (UTC+1)** volle Real-BT-Sitzung (BCL, SAS, CDS, `ipaThirdParty`-Hello) — **MyBMW/Connected**, nicht iDriveLab-Session `222437` |
| `GET /api/diagnostics?limit=20` | letzte `bluez-bridge`-Ereignisse bis ca. **18:49 UTC**; für **22:24 UTC** kein neues Bridge-Event zur fehl-Session |
| Prozess | `iDriveSim.Web` auf **:38304**; Forward **127.0.0.1:38306** |

**Schluss:** Session `222437` lieferte **keine** Socket-Bytes in der Inbox. Um **23:23 Ortszeit** nutzte **MyBMW** dieselbe CSR-Kopplung erfolgreich (Journal) — plausibel **Kanal-Konkurrenz** beim unmittelbar folgenden iDriveLab-RFCOMM-Versuch (**23:24**). Nicht verwechseln mit „Sim komplett tot“.

**Nicht geprüft (SSH zu `192.168.178.108` von diesem Host blockiert):** `systemctl is-active idrivesim-rfcomm-bridge`, `/opt/idrivesim/bt_host_a2dp.sh start`. Diese Schritte stehen in der Empfehlung [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md).

---

## Nächster Nachweis-Lauf (Operator)

1. In Android-Bluetooth **BMW 38304 verbunden** (nicht nur gekoppelt).
2. Auf CSR-Host: A2DP-Brücke + `idrivesim-rfcomm-bridge` **active**; iDriveSim mit **Real-BT** (`IDRIVESIM_REAL_BT=1`).
3. iDriveLab: Transport **RFCOMM / Kanal 6**, **kein** paralleles AAIdrive auf demselben SPP.
4. Nach Fehler **5–10 s** warten, erneut verbinden.
5. Erfolg: `RFCOMM_OPEN`, `HANDSHAKE`, `packets.bin` &gt; 0 innerhalb weniger Sekunden — Vergleich mit `20261211-143009`.

---

## Querverweise

- Empfehlungen (Merge + Maßnahmen): [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md)
- Inbox-Runbook: [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md)
- iDriveLab Kurznotiz: [iDriveLab `docs/lab-results-20261212-222437.md`](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results-20261212-222437.md)