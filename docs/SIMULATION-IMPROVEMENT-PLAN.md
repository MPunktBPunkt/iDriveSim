# iDriveSim — Verbesserungsplan (Simulation näher am F20 / AAIdrive)

Stand: **31. Dezember 2026** (Nachtrag RHMI/Basic: [PLAN-BASIC-RHMI-PARITAET-20261225.md](PLAN-BASIC-RHMI-PARITAET-20261225.md); **M2b/M3** umgesetzt; **S1–S4** siehe unten)

**31.12.2026 — Slices S5–S6:** [2026-12-31-np-display-cycle-and-mirror-handle26.md](lab/2026-12-31-np-display-cycle-and-mirror-handle26.md) — NP display rotate/auto-cycle + playback sim; mirror handle **26** / model **531** + `inject-frame?mirror=1`.

**31.12.2026 — Slices S1–S4 (iDriveLab:** [idrivesim-parity-slices-20261231.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/idrivesim-parity-slices-20261231.md)):

- **S1 / P2.3:** `rhmi_setState` / `rhmi_getState`, `IDRIVESIM_RHMI_STRICT_STATE` — Shell-`setData` **MISSING** in `audioHmiState` 11/16/18 (F20 #043).
- **S2 / P2.1:** PiDrive-Listen-Fixture **570** (+ Golden JSON).
- **S3 / P2.2:** `rhmi_setProperty` VISIBLE + `LIST_COLUMNWIDTH` (property 6) im Layout-Book.
- **S4 / P5:** CDS-Default `averageSpeed`, `acceleratorPedal` für Basic Fahrerprofil am Sim.

**Zweck:** Priorisierter Fahrplan, um den Labor-Simulator von „grünes SAS + Music-Spine + FIELD-Caps“ zu einem **trainierbaren Surrogat** für iDriveLab und AAIdrive auszubauen — insbesondere **RHMI-Grafik**, **Screen Mirroring (IMAGEDATA)** und Lücken, die Felddaten und Audits seit Dezember 2026 sichtbar machen.

**Abgrenzung:** iDriveSim bleibt **kein** vollständiger NBT-Evo-Clone (kein BMW-PKI-Trust-Store, kein echter Media-Decoder). Ziel ist **evidence-first**: Verhalten, das in Inbox-Sessions und Captures belegt ist, reproduzierbar machen und Regressionen sichtbar halten.

**Quellen:** [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md), [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md), [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md), [F20-RHMI-SUFFICIENCY.md](F20-RHMI-SUFFICIENCY.md), iDriveLab [RHMI-GRAPHICS-AND-SCREEN-MIRROR-DEVELOPER-GUIDE.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/RHMI-GRAPHICS-AND-SCREEN-MIRROR-DEVELOPER-GUIDE.md), technology-audit [A-2026-188](https://github.com/MPunktBPunkt/technology-audit/tree/main/audits/bmw-rhmi-imagedata-wire-2026-12), Feldtag [lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results-20261214-f20-vehicle-aaidrive-idrivelab.md).

---

## 1. Ist-Stand (kurz)

| Bereich | Heute im Sim | F20 / AAIdrive-Referenz |
| --- | --- | --- |
| Transport RFCOMM → BCL → Etch | ✓ Brücke, optional `STRICT_BCL` | Kanal 6/10, Watchdog 5001, OPEN 4004 |
| SAS | AcceptAny / Observe / **F20 observed** + Rate-Limit | Kit-Merge-Wire, Challenge 16 B, Login 512 B |
| RHMI Capabilities | Wire-exakt **5306 B / 176 Keys** (Default) | Identisch im Tunnel-Ping-Feldtest |
| Music RHMI Spine | B3 Handle-23-Pfad, `checkResource`/`setResource`, Modelle **444–447**, 458, … | AAIdrive Music DESCRIPTION + `setData` |
| HU-Vorschau Web | Text/Menü aus Music-`setData`, FIELD-Overlay „Screen Mirroring“ als **Fake-Navigation** | Echtes Mirror = **JPEG/PNG über IMAGEDATA**, Map-`VirtualDisplay` |
| `rhmi_setData` Decode | Strings, Listen, Gauge — **kein** `RHMIResourceData(IMAGEDATA)` | Map-App / Screen-Capture-Pipeline |
| myBMW-Tunnel | **Optional** `IDRIVESIM_TCP_ETCH_TUNNEL=1` + `adb reverse` (15.12.2026) | `127.0.0.1:4007` rohes Etch, OEM hält BT |
| iDriveLab RHMI-Shell | Sim trainiert Music; Lab bringt **minimales DESCRIPTION-XML** (P3) | Eigenes Layout + später Grafik |

---

## 2. Leitziele

1. **iDriveLab** kann am Sim **dieselbe Etch-Sequenz** üben wie am F20 (SAS → Capabilities → `rhmi_create` → Resources → `initialize` → `setData`), ohne dass „param handle invalid“ durch fehlende Stub-Zustände **fälschlich grün** wirkt.
2. **Screen Mirroring** ist im Labor **sichtbar** (Web-Preview + optional Stub-Ablehnungen), auch ohne gmap-APK auf dem Telefon.
3. **Inbox-getriebene Regression:** neue `~/idrive-lab/inbox/`-Sessions verschlechtern messbare Metriken nicht (Script/CI).
4. **Tunnel-Parität** (später): iDriveLab `MYBMW_TUNNEL` gegen Sim testbar, ohne echtes myBMW am Desk.

---

## 3. Arbeitspakete

### P0 — RHMI-Ressourcen & Session-Tiefe (Basis für Grafik)

**Problem:** Viele Apps (inkl. künftiges iDriveLab-Layout) brauchen **IMAGEDB/TEXTDB** und korrekte **Resource-Cache**-Semantik. Heute: Music-DESCRIPTION seed + `setResource`-XML-Parse; TEXTDB/IMAGEDB teils nur über `checkResource`-Hits abgedeckt.

| # | Maßnahme | Nutzen | Hinweise |
| --- | --- | --- | --- |
| P0.1 | **Fixtures** aus AAIdrive-Feldjournal: `DESCRIPTION` + `IMAGEDB` + `TEXTDB` für **map** / **smartthings** / minimales Lab-XML unter `fixtures/rhmi/apps/<id>/` | Upload-Pfad wie Connected-Assets | Bytes aus `aaidrive-lab-20261214-150421/rhmi/` (kein Git mit Secrets — Hashes + Größen in README) |
| P0.2 | Stub: `rhmi_setResourceCached` explizit (Digest-Hit vs. Miss, gleiche Semantik wie `checkResource`) | Entspricht AAIdrive-Cache-Pfad | Verknüpft mit `MusicRhmiSpine.DescriptionSha256Hex` |
| P0.3 | Nach `rhmi_initialize`: **State-Machine** „app ready“ — `setData` auf unbekanntes Modell → konfigurierbar `ServiceException` (wie HU) vs. Lab-lax | Trainiert iDriveLab-Fehlerpfade | Toggle `IDRIVESIM_RHMI_STRICT_MODELS=1` |
| P0.3b | **iDrive Basic ID5:** Toolbar-`imageIdModel` **465–475** nur `IMAGEID` (JPEG → `MALFORMED`); `rhmi_addActionEventHandler` ohne `actionId` → `HU_EXCEPTION` im Feldprofil | F20 #36/#37, E21d | `RhmiM2bShellSetDataTests`, `RhmiM3ActionHandlerTests` |
| P0.4 | **Outbound** `rhmi_onHmiEvent` / `rhmi_onActionEvent` für **Map-Widgets** (`kind=map`) getrennt von Music-`kind` | Feldjournal-Unterscheidung | Audit A-2026-188: `kind=map` ≠ Mirror |

**Erfolg:** iDriveLab P3-Shell (kleines XML) durchläuft am Sim **initialize + setData** auf definierten Modellen ohne Stub-Lücken.

---

### P1 — Screen Mirroring & IMAGEDATA (Schwerpunkt)

**Problem:** Feldtest mit **nomap** labdbg lieferte **kein** `screen-mirror-journal`; Live-Bild braucht **gmap** + `FrameUpdater`. Der Sim kann die **Wire- und Preview-Seite** trotzdem vorbereiten.

Referenzpipeline (AAIdrive): `VirtualDisplay` → JPEG → `RaImageModel` → `rhmi_setData(..., RHMIResourceData(IMAGEDATA, bytes))` + **Focus** über `rhmi_triggerEvent` ([iDriveLab RHMI-Guide §9](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/RHMI-GRAPHICS-AND-SCREEN-MIRROR-DEVELOPER-GUIDE.md)).

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P1.1 | **`RhmiSetDataDecoder`:** `RHMIResourceType.IMAGEDATA` und `IMAGEID` dekodieren (Länge, Magic JPEG/PNG) | Zähler + Web-Preview |
| P1.2 | **`RhmiBehavioralSimulator`:** Bild-Modell pro Handle speichern; letzter Frame + Metadaten (WxH, Bytes, FPS-Schätzung) | `/api/screens/current` oder neuer Endpoint `/api/rhmi/live-frame` |
| P1.3 | **Web-UI:** Panel „Live frame“ (Base64-JPEG-Anzeige, Throttle wie Phone ~1 Hz) | Entwickler sieht Mirror ohne F20 |
| P1.4 | **Synthetischer Frame-Feeder:** CLI/REST `POST /api/lab/inject-frame` (PNG/JPEG) → erzeugt wire-korrektes `setData` **inbound** als ob vom Telefon | Test ohne Android VirtualDisplay |
| P1.5 | **Map-RHMI-Spine** (minimal): separates `rhmi_create` mit App-ID aus Map-DESCRIPTION; ein **Vollbild-Image-Model** + Focus-Event-Replay aus Fixture | Parity zu `FullImageView` |
| P1.6 | Optional: **Ablehnung** großer Frames (MTU/BCL-Fragmentierung): Konfigurierbares Limit (z. B. >256 KiB → `ServiceException`) | Stress wie schwaches BT |

**Erfolg:** Integrationstest: inject-frame → Decoder → Preview zeigt Bild; Inbox-Analyzer meldet `imagedata_bytes` pro Session.

**Nicht in P1:** Echter Google-Maps-Renderer auf dem Host — nur **Transport + RHMI-Semantik**.

---

### P2 — RHMI-Verhalten verfeinern

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P2.1 | **Listen-/Tabellen-Modelle** aus iDriveLab/AAIdrive-Captures erweitern (nicht nur Music 458) | Eigene Apps mit `raListModel` |
| P2.2 | **`rhmi_setProperty`** (Sichtbarkeit/Enabled) im Stub auswerten und in `RhmiDescription`-Renderer spiegeln | XML `visible`-Bindings |
| P2.3 | **`rhmi_getState` / `rhmi_setState`** mit Zustandsgraph aus geparstem DESCRIPTION | Seitenwechsel in Vorschau |
| P2.4 | **AM-Welle:** Timing von `am_create` → `am_registerApp` → RHMI-Upload wie B3-Trace (Reihenfolge-Tests) | Stoppt „registerApp vor Resource“-Hangs |
| P2.5 | **AV-Stubs:** `av_requestConnection` / `av_connectionGranted` / `connectionDenied` konfigurierbar | Music + künftige Mirror-Audio |
| P2.6 | F20-Sufficiency-Strings (**PiDrive**-Probe) als **Preset** in Sim + Dokumentation | Schließt [F20-RHMI-SUFFICIENCY.md](F20-RHMI-SUFFICIENCY.md) am Sim vor Feld |

---

### P3 — Transport & myBMW-Tunnel-Simulation

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P3.1 | **Etch-only TCP listener** auf `127.0.0.1:4004–4008` (Host oder Termux-Test), gekoppelt an **dieselbe** `EtchSasStub`-Instanz wie BCL | iDriveLab `MYBMW_TUNNEL` ohne myBMW ([CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) §4) |
| P3.2 | Kein BCL auf Tunnel-Socket; SAS/RHMI identisch zu RFCOMM-Pfad | Entspricht CarProber |
| P3.3 | **Diag:** Verbindungsart in Session-JSONL (`origin=tcp-tunnel` vs `bluez-bridge`) | Analyzer-Diff |

**Erfolg:** `linkProfile=idrivesim` + Tunnel-Mode in iDriveLab gegen Sim — Capabilities-Ping wie Feldtag `20261212-222327`, aber gegen Sim.

---

### P4 — SAS & iDriveLab-F20-Training

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P4.1 | Policy **`authorized_wire`:** PKCS#7 mit SHA/Größe aus Fixture **6774 B** → Challenge; andere → observed reject | **Erledigt 16.12.2026** — `SasAuthorizedWire`, Env `IDRIVESIM_F20_SAS_CERT_POLICY=authorized_wire` |
| P4.2 | OEM-ähnliches **3252 B** weiter unter `observed` (Fall A) | iDriveLab lernt REJECTED ohne Auto |
| P4.3 | Dokumentierte Matrix Env-Flags in `doctor` / `GET /api/lab-readiness` | Operator wie [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md) |

---

### P5 — CDS, Tunnel-Fehler, Nebenpfade

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P5.1 | **CDS `error:401`** auf ausgewählte Properties (Feld: `navigation.currentPositionDetailedInfo`) | iDriveLab Register-Triage |
| P5.2 | **Property-Change-Events** zeitgesteuert (GPS-Snapshot aus Inbox 14.12.) | Dynamische Register |
| P5.3 | **BCL MTU / Fragmentierung:** 667-Byte-Chunks in Tests für große `setResource` | Erklärt Timeouts bei 92 KiB DESCRIPTION |
| P5.4 | **Multi-Client:** separater CDS-Etch-Handle nach SAS (wie AAIdrive-Wellen) | Langfristig |

---

### P6 — Werkzeuge, Regression, Prozess

| # | Maßnahme | Nutzen |
| --- | --- | --- |
| P6.1 | **`analyze_idrivelab_session.py`:** Spalten RHMI (`setResource` MB, `imagedata` count, max frame size) | Inbox → Backlog |
| P6.2 | **`import_idrivelab_cds.py` / neues `import_rhmi_resources.py`** | Auto-Fixtures aus Feld |
| P6.3 | CI-Erweiterung **`verify-idrivesim-f20-parity.sh`** + Golden-Sessions aus Inbox | Main schützt Parität |
| P6.4 | **Replay-Modus:** JSONL Etch aus B3/Feld in Stub einspeisen | Deterministische UI-Tests |
| P6.5 | Web **Debug:** TRANSPORT + Etch-Counter + letzter RHMI-Fehler (`ServiceException`-Text) | Weniger Logcat am 7T |

---

## 4. Empfohlene Reihenfolge (Roadmap)

```mermaid
flowchart LR
  P0[P0 RHMI Resources]
  P1[P1 IMAGEDATA / Mirror]
  P2[P2 RHMI Feinheit]
  P3[P3 TCP Tunnel]
  P4[P4 SAS authorized_wire]
  P6[P6 Inbox Regression]

  P0 --> P1
  P0 --> P2
  P1 --> P2
  P0 --> P3
  P4 --> P3
  P1 --> P6
  P2 --> P6
```

| Phase | Kalender (grober Vorschlag) | Liefergegenstand |
| --- | --- | --- |
| **M1** | 1–2 Wochen | P0.1–P0.3 + P1.1–P1.3 (Decoder + Preview) |
| **M2** | 2–3 Wochen | P1.4–P1.5 Map-Spine minimal + P2.6 PiDrive-Preset |
| **M3** | parallel iDriveLab F20 | P4.1 + P6.1; Feld-Feedback in Fixtures |
| **M4** | nach erstem grünen Lab-SAS am F20 | P3.1 Tunnel-Listener; P2 AM-Welle |

---

## 5. Abnahme / „Sim gut genug“

Mindestens für **iDriveLab-Entwicklung ohne F20**:

- [x] SAS: `AcceptAny`, `observed`, **`authorized_wire`**; optional `IDRIVESIM_ETCH_REQUIRE_SAS` / `IDRIVESIM_F20_SAS_BLOCK_RELOGIN`.
- [ ] `rhmi_getCapabilities` byte-identisch zum Feld-Fixture (bereits Default).
- [ ] Fremdes DESCRIPTION-XML (iDriveLab) → `initialize` + `setData` auf mindestens **einem** Text- und **einem** Bildmodell.
- [ ] **IMAGEDATA:** injizierter JPEG erscheint in Web-Preview; Decoder-Tests grün.
- [ ] `rhmi_onActionEvent` aus Vorschau löst Stub-ACK-Kette (bereits Music — erweitert auf Map-Handle).
- [ ] Inbox-Session `linkProfile=idrivesim` mit `manifest.state=complete` — Analyzer ohne kritische `UNHANDLED` Etch-Methoden aus der AAIdrive-Kernliste.

Für **Screen-Mirror-Feldparität** zusätzlich (später, mit gmap labdbg):

- [ ] Journal-Export `screen-mirror-journal.jsonl` gegen Sim-Replay vergleichbar (Frame-Größenverteilung, Intervall ~1 s).

---

## 6. Weitere sinnvolle Themen (kurz)

Diese Punkte sind **nicht** oben als eigene Epics aufgebläht, lohnen aber bei Gelegenheit:

- **Audio/A2DP:** Sim macht kein Hören — nur AV-Etch-Stubs; echter Ton bleibt Handy/F20.
- **USB-AOA-Pfad** (Port 4004 am Desk): in [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) erwähnt — optional zweiter Tunnel-Typ.
- **Pairing / DEADBEEF:** weiter über Eligibility-Docs; Sim soll falsches CoD **bewusst** liefern (`DEADBEEF_ELIGIBILITY.md`).
- **Screen-Mirror-Journal auf dem Telefon:** eher **AAIdrive labdbg** / iDriveLab — Sim liefert **Referenz-Frames** zum Abgleich.
- **Performance:** Lasttest viele `rhmi_setData` pro Sekunde (Map) mit Fragmentierung — separates Stress-Profil.
- **iDriveSim.Web ↔ PiDrive:** JSON-Menüs aus [PIDRIVE-MENU.md](PIDRIVE-MENU.md) mit RHMI-XML koppeln (gemeinsame DESCRIPTION-Quelle).

---

## 7. Querverweise

| Dokument | Rolle |
| --- | --- |
| [implementation-plan.md](implementation-plan.md) | Web/UI/Diagnostics (älterer UI-Plan) |
| [STAND-20261213-IDRIVELAB-SIM-LAB.md](STAND-20261213-IDRIVELAB-SIM-LAB.md) | Lab-Snapshot Dez 2026 |
| [RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md) | Verbindungs-Empfehlung |
| iDriveLab [SIMULATOR-TUNING-BACKLOG.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/SIMULATOR-TUNING-BACKLOG.md) | **App-seitige** Tuning-Items |
| iDriveLab [F20-IDRIVELAB-LOGIN-FIELD-PLAN.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/F20-IDRIVELAB-LOGIN-FIELD-PLAN.md) | Echtes Auto — komplementär zum Sim |

*Bei Widerspruch zwischen Plan und neuem Feldbefund gilt die Inbox-Session (evidence-first).*