# iDriveLab — Session-Inbox für Simulator-Tuning

Stand: 11. Dezember 2026.

Die Android-**Forschungsconsole [iDriveLab](https://github.com/MPunktBPunkt/iDriveLab)** (Paket `lab.idrive.console`) ersetzt schrittweise das Konzept in [Android-Hilfsapp](ideas/android-hilfsapp.md): RFCOMM Kanal 6, BCL, Etch/SAS über myBMW, `rhmi_getCapabilities`, `am_registerApp`, `rhmi_setData`, CDS-Lesen. Jede Verbindung erzeugt ein **Session-Bundle** mit Rohbytes und Parser-Ereignissen.

**Zweck für iDriveSim:** Sessions vom **echten F20** (`linkProfile=vehicle-bmw`) mit Sessions gegen **diesen Simulator** (`linkProfile=idrivesim`) vergleichen — Bytes, Reihenfolge, Capabilities-Map, CDS-Antworten — und Stubs (`FieldCapabilities`, `EtchSasStub`, CDS-Profile) näher ans Feld bringen.

---

## Ablageort (Research-Host)

Typischer Debian-Lab-User (z. B. `martin@192.168.178.187`):

| Pfad | Inhalt |
|------|--------|
| `~/idrive-lab/inbox/session-<id>/` | Vollständiges Session-Verzeichnis (SFTP **Senden** aus der App) |
| `~/idrive-lab/inbox/status/status-*Z.json` | App-Schnappschuss (`idrive-lab-app-status`), kein Bytestrom |
| `~/idrive-lab/dist/iDriveLab-debug.apk` | Debug-APK (Update holen) |
| `~/idrive-lab/dist/probe.json` | Optionales Plugin (Menüzeilen, Register-Namen) |

`<id>` = UTC `yyyyMMdd-HHmmss` (Ordnername **ohne** `session-` Präfix in der ID; der **Pfad** heißt `session-<id>`).

Geplant/später dokumentiert in iDriveLab: Dienst unter `/srv/idrive-lab/` und Job-Bridge (`submit` / `status` / `result`). Für Agenten reicht zunächst **`~/idrive-lab/inbox/`**.

---

## Verzeichnislayout einer Session

Kanonische Spezifikation: **[`docs/SESSION-FORMAT.md`](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/SESSION-FORMAT.md)** im iDriveLab-Repo.

```
session-<id>/
├── manifest.json       # state: recording | complete | partial; startedAt, endedAt
├── metadata.json       # Telefon, BT-Name/MAC/Kanal, headUnit, linkProfile
├── events.jsonl        # Ereignisse (UTC), Richtung, name, protocol, semantic
├── packets.bin         # Verketteter Socket-Strom (Evidenz — nicht wegwerfen)
├── packets.jsonl       # Offset, Länge, Richtung, timestamp pro Chunk
├── capabilities.json   # Dekodierte RHMI-Map nach rhmi_getCapabilities
├── cds.jsonl           # cds_*-Ereignisse
└── rhmi/
    ├── events.jsonl    # rhmi_* inkl. _result_rhmi_*
    └── resources.json  # in 0.3.x noch leer (kein RHMI-Upload)
```

**Zeit:** `events.jsonl` und `packets.jsonl` nutzen **ISO-8601 UTC** (`…Z`). Die App zeigt LIVE/Session-Start zusätzlich in **Geräte-Lokalzeit**; die Inbox bleibt UTC für Diff-Skripte.

**Große Frames** (Zertifikat, ~5,3 KB Capabilities): vollständig in `packets.bin`; in `events.jsonl` oft ohne `rawHex`, dafür `packetSeq` → Chunk in `packets.jsonl` nachschlagen.

---

## Sim vs. Fahrzeug erkennen

In **`metadata.json`** (ab iDriveLab 0.3.8):

| `linkProfile` | Bedeutung |
|---------------|-----------|
| `idrivesim` | Lab-Gegenstelle BMW 38304 / MAC `00:1A:7D:DA:71:02` |
| `vehicle-bmw` | Anderer Bluetooth-Name mit „BMW“ (beobachtetes Fahrzeug/HU) |
| `unknown` | Nicht klassifiziert |

`headUnit.evidence`: `SIMULATOR` vs. `OBSERVED` (Peer-Klasse, nicht Parser-Herkunft).

In **`capabilities.json`**: `linkProfile` wie oben; `evidence: OBSERVED` = Map wurde in **dieser** Session vom Peer empfangen. Inhalt der 176 Einträge vergleicht man mit [`fixtures/b3_gateb_20261121/rhmi/field_capabilities.json`](fixtures/b3_gateb_20261121/rhmi/field_capabilities.json) und [capabilities.md](ideas/capabilities.md).

**Hinweis:** `events.jsonl` → Feld `evidence: SIMULATOR` bei dekodierten HU-Frames bedeutet „Parser-Form aus iDriveSim-Doku“, **nicht** „Peer ist der Simulator“. Für die Gegenstelle immer **`metadata.linkProfile`** verwenden.

---

## Agent-Ablauf: Simulation verbessern

1. **Zwei Sessions wählen:** eine `vehicle-bmw` (F20-Fahrt), eine `idrivesim` (gleiche App-Version, ähnlicher Ablauf: SAS → Capabilities → Menü → CDS).
2. **Rohstrom:** `packets.bin` + `packets.jsonl` diffen (Timing, Länge, fehlende/zusätzliche BCL/Etch-Frames).
3. **Semantik:** `events.jsonl` / `cds.jsonl` / `rhmi/events.jsonl` nach Methodennamen filtern (`sas_`, `rhmi_`, `cds_`, `am_`).
4. **Capabilities:** `capabilities.json` `items[]` gegen `field_capabilities.json` und gegen iDriveSim-`BuildRhmiCapabilitiesPayload` / `--lab-caps`-Stub.
5. **CDS:** `cds_onPropertyChangedEvent` in `cds.jsonl` — JSON-Werte und `ident` gegen [FIELD-CDS.md](FIELD-CDS.md) und Sim-CDS-Profil.
6. **Änderung in iDriveSim:** Fixture oder Stub anpassen, erneut iDriveLab-Lauf `idrivesim` → erneut **Senden** → erneuter Diff bis `vehicle-bmw`-Trace passt (oder dokumentierte Abweichung bleibt).

### Hilfsskripte (iDriveSim-Repo)

```bash
scripts/analyze_idrivelab_session.py ~/idrive-lab/inbox/session-<id> --compare-caps
scripts/import_idrivelab_cds.py ~/idrive-lab/inbox/session-<id> -o /tmp/cds.json --simulator-only
```

**Simulator-Schärfe:** `IDRIVESIM_STRICT_BCL=1` (oder `dotnet … listen --strict-bcl`) lehnt Etch auf 4004 ab, bis das Telefon **HANDSHAKE** und **OPEN 4004** gesendet hat — trainiert iDriveLab auf F20-BCL vor dem Autotag. Ohne Flag bleibt das bisherige tolerant Verhalten (AAIdrive/iDriveLab-Minimalpfad).

**F20 SAS (Fall A + Rate-Limit):** `IDRIVESIM_F20_SAS_CERT_POLICY=observed` und optional `IDRIVESIM_F20_SAS_RATE_LIMIT=1` — gleiche Ablehnungstexte wie Inbox `174846` (invalid/expired, dann *Too many login attempts* bei identischem PKCS#7). Für grünes SAS/RHMI am Sim Policy `off` lassen (AcceptAny). Übersicht: [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md).

**F20 Music spine (B3):** standardmäßig an (`IDRIVESIM_F20_MUSIC_SPINE=0` zum Abschalten). Layout-Seed für Handle 23, `av_connectionGranted` nach `av_requestConnection`, Vorschau sendet **`rhmi_onActionEvent`** bei RHMI-Zeilen mit bekannter Wire-Action.

**Capabilities-Bytes:** Field B3 liefert standardmäßig die wire-exakte **5306 B**-Antwort aus `field_rhmi_getCapabilities_result.bin` (nicht nur neu encodierte ~5313 B).

Protokoll-Hashes und Ports: [BT-PARAMETERS.md](BT-PARAMETERS.md). SAS-Ablauf: [F20-SAS-AUTHENTISIERUNG.md](F20-SAS-AUTHENTISIERUNG.md).

---

## Bezug zu iDriveSim-Artefakten

| iDriveLab-Session | iDriveSim |
|-------------------|-----------|
| `_result_rhmi_getCapabilities` / `capabilities.json` | [FIELD-CAPS.md](FIELD-CAPS.md), `field_capabilities.json` |
| `cds.jsonl` | [FIELD-CDS.md](FIELD-CDS.md), CDS-Profile / `IDRIVESIM_CDS_PROFILE` |
| `packets.bin` (BCL/Etch) | `BclSessionRunner`, [ETCH-SAS-STUB.md](ETCH-SAS-STUB.md), [B3-GOLDEN-TRACE.md](B3-GOLDEN-TRACE.md) |
| SAS-Zertifikat/Login in `events.jsonl` | `EtchSasStub`, Observe/Strict-Modi |

---

## Was die Inbox nicht enthält

- Kein Android-Logcat, kein myBMW-internes Signieren (nur Etch-Frames auf dem HU-Socket).
- Kein A2DP/HFP-Mitschnitt.
- Kein VIN in Metadaten (bewusst); `vehicle.VIN` wird in der App nicht abgefragt.

Für reine Bluetooth-Schnittstellen-Analyse zusätzlich [BLUETOOTH-CAPTURE.md](BLUETOOTH-CAPTURE.md) und Host-`btmon` — ergänzt, ersetzt nicht, `packets.bin`.