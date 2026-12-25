# Implementierungsplan: iDrive Basic RHMI → iDriveSim-Parität (24.12.2026 Feld → Sim)

**Stand:** 25. Dezember 2026  
**Zielgruppe:** Implementierungs-Agent (Cursor/CI) auf dem **Research-Host**  
**Auftraggeber-Kontext:** Erfolge vom **24.12.2026** (F20 #33/#34 READY, W0-Digest-Matrix, 7T-Sim-Smokes) in den Simulator überführen — **evidence-first**, zwei Profile **`lab`** vs. **`f20-field`**.

**Verwandt (nicht ersetzen):**

- Roadmap RHMI/Mirror/Tunnel: [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md)
- HU-Abweichungen iDriveLab/AAIdrive: [PLAN-HU-PARITAET-20261215.md](PLAN-HU-PARITAET-20261215.md)
- F20-SAS/BCL-Env: [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md)
- Tunnel Pfad B: [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md)
- Letzter Basic-7T-Bericht im Sim-Repo: [lab-results-20261222-basic-7t-idrivesim-tunnel.md](lab-results-20261222-basic-7t-idrivesim-tunnel.md)

---

## 1. Mission (eine Zeile)

Den **EtchSasStub** so erweitern, dass iDrive Basic am Sim **dieselben RHMI-Outcomes** zeigt wie am F20 — wenn das **simulierte SAS-APP-Leaf** die Ressourcen-Digests trägt — und **ablehnt**, wenn nicht; plus **Handler-Strenge** (`actionId` auf `rhmi_addActionEventHandler`) und **Regressionstests** + **7T-Skripte**.

**Nicht Ziel:** Spotify-OAuth, echte JPEG-Decoder, vollständiger BMW-PKI-Trust-Store, 1:1-Copy der gesamten ID5-UI-Grafik (siehe P1 in SIMULATION-IMPROVEMENT-PLAN).

---

## 2. Repos, Pfade, Hosts

| Was | Pfad / Adresse |
|-----|----------------|
| **Dieser Plan** | `idrivesim/docs/PLAN-BASIC-RHMI-PARITAET-20261225.md` |
| **Simulator-Code** | `/home/martin/projects/idrivesim` |
| **App + Lab-Skripte + Doku** | `/home/martin/projects/idrivelab` |
| **Research-Host** | DebianCursor `192.168.178.187`, User `martin` |
| **Dist (nicht Git)** | `~/idrive-lab/dist/iDriveBasic-debug.apk`, `iDriveBasic-debug.version.txt` |
| **Inbox (nicht Git)** | `~/idrive-lab/inbox/` (`basic-menu/`, `basic-verify/`, `session-*`) |
| **Sim-Dienst** | User-Unit `idrivesim-web.service`, Vorschau `http://192.168.178.187:38304/` |
| **Lab-Handy 7T** | OnePlus HD1900, USB-Serial **`e095fdd8`**, WLAN **`192.168.178.43`**, BT-MAC **`48:01:C5:6A:4A:1C`** → `IDRIVESIM_PEER_ONEPLUS` |
| **Kanonische Lab-Ausstattung** | iDriveLab: `docs/DEVELOPER-LAB-EQUIPMENT.md` |
| **7T ADB-Matrix** | idrivesim: [LAB-PHONE-ADB-CAPABILITIES.md](LAB-PHONE-ADB-CAPABILITIES.md) |

**Gradle-Basic bauen** (im idrivelab-Repo):

```bash
cd /home/martin/projects/idrivelab
export JAVA_HOME="${JAVA_HOME:-$HOME/.gradle/jdks/eclipse_adoptium-17-amd64-linux.2}"
export ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
./gradlew :app-basic:publishBasicDist
```

---

## 3. Feldbeweise vom 24.12. — wo lesen

### 3.1 Narrativ (iDriveLab Git, `docs/`)

| Dokument | Inhalt für den Sim |
|----------|-------------------|
| [lab-results-20261224-rhmi-gesamtbericht.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-rhmi-gesamtbericht.md) | Gesamtlogik: SAS-Leaf ↔ Digest-Liste ↔ `setResource`; Sim **known-divergent** für unauthorized Bytes |
| [lab-results-20261224-f20-basic-0211-run33-ready.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-f20-basic-0211-run33-ready.md) | **E21d:** `actionId=-1` → READY (Musik-AM-Identität) |
| [lab-results-20261224-f20-basic-0212-run34-ready.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-f20-basic-0212-run34-ready.md) | **E21e:** gleiche ID5-Bytes, **`lab.idrive.basic.rhmi`**, READY + View |
| [lab-results-20261224-f20-basic-028-id5.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-f20-basic-028-id5.md) | #27 Upload OK ohne READY vor Handler-Fix; Action-Handler `HU_EXCEPTION` ohne `actionId` |
| [lab-results-20261224-basic-7t-0214-sim-ssh-debug.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-basic-7t-0214-sim-ssh-debug.md) | 7T Abend: Tunnel AUTH, `rhmi/ready`, SSH Debug-RPC |
| [basic/BUNDLED-LAB-ASSETS.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/BUNDLED-LAB-ASSETS.md) | SAS-Assets + ID5-Größen/Hashes |
| [basic/RHMI-EVIDENCE.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/RHMI-EVIDENCE.md) | Claim-IDs E16b, E21d, E21e, E7/E17/E18 |
| [basic/RELEASE-CHECKLIST.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/RELEASE-CHECKLIST.md) | Reihenfolge 7T-Skripte |
| [lab-results-20261225-f20-basic-0215-dec25-tagesauswertung.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261225-f20-basic-0215-dec25-tagesauswertung.md) | **#35–#37**, 0.2.15 Shell-Wire, Debug-RPC, HU-Fotos |
| [lab-results-20261225-f20-basic-0214-run35-e22-field.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261225-f20-basic-0214-run35-e22-field.md) | #35 `shell_bindings_empty`, Action-Matrix |
| [basic/ID5-DESCRIPTION-MAP.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/ID5-DESCRIPTION-MAP.md) | Desk-Landkarte **audioHmiState 24**, Toolbar **198–213 / 238–243**, Modelle **447…458** |
| [basic/E22-ACTION-RESEARCH.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/E22-ACTION-RESEARCH.md) | Nächste Feldläufe **#38a/b**, **#39** (nicht Sim-Pflicht, aber Gold-Traces) |

Lokal (falls Clone vorhanden): `/home/martin/projects/idrivelab/docs/lab-results/lab-results-20261224-*.md`.

### 3.2 Rohdaten (Research-Host, nicht Git)

| Artefakt | Pfad |
|----------|------|
| F20 Export **#34** | `~/idrive-lab/inbox/basic-menu/run-*-34-*.json` (siehe Run34-Doku) |
| F20 **#36/#37** (0.2.15) | `~/idrive-lab/inbox/basic-menu/run-*-36-*.json`, `run-*-37-*.json` (lang: `…99edd24c…` mit **DEBUG_WIRE**) |
| HU-Fotos 25.12. (Git) | idrivelab `docs/basic/screenshots/f20-field-20261225-hu-*.jpg` |
| 7T RHMI-Logs 24.12. | `~/idrive-lab/inbox/basic-verify/basic-7t-rhmi-menu-20261224T*.log` |
| UI-Dumps Automation | `~/idrive-lab/inbox/basic-verify/ui-rhmi-20261224T*/` |
| W0 nachrechnen (Desk) | `cd idrivelab && python3 tools/rhmi-digest-matrix.py` (PKCS#7 unter `app-basic/src/main/assets/secrets/`) |

### 3.3 Kanonische Bytes (APK-Assets, idrivelab)

| Ressource | Größe | SHA-256 |
|-----------|------:|---------|
| ID5 DESCRIPTION | 92 085 | `8e1d0b21f6d7d554683e341d47d57aa50768a81679d9846c2b02306dfefafd76` |
| ID5 TEXTDB | 393 | `075b21ee7693ccf289679a24ff9b5e3dbe380b132e9d5eab4d8866769fdfdbea` |
| ID5 IMAGEDB | 162 483 | `bb927bab7d37519c0ee39f48e91c466e31165ff8ab5a5ec675c4cc7647733d40` |
| `basic-minimal` DESCRIPTION | 933 | `7a68e6b55cf815c4464c97b3b66e91dcdedef76c40f7056e83541b2e1a737e7e` |
| LAB_MINIMAL (iDriveLab) | 930 | `b7224f4f962565b9…` (voll in `RhmiPartnerDigests`) |

APK-Pfade: `idrivelab/app-basic/src/main/assets/rhmi/id5/`, `…/secrets/sas-app-spotify.p7b`, `sas-app.p7b`.

### 3.4 Bereits im idrivesim-Code (Ausgangslage)

| Komponente | Datei | Stand |
|------------|-------|-------|
| Basic/lab MD5/SHA Konstanten | `src/iDriveSim.Bcl/Etch/RhmiPartnerDigests.cs` | ✓ |
| Resource-Policy lab vs f20-field | `src/iDriveSim.Bcl/Etch/RhmiResourcePolicy.cs` | `Observed()` = Music B3 + LAB_MINIMAL + basic-minimal; **kein** SAS-Leaf-Modell |
| Stub RHMI | `src/iDriveSim.Bcl/Etch/EtchSasStub.cs` | **M2b/M3** ✓ (`setData`-Typen, `actionId` auf `addActionEventHandler`) |
| Music ID5 DESCRIPTION | `src/iDriveSim.Bcl/Etch/MusicRhmiSpine.cs` | SHA = ID5 DESCRIPTION |
| Paritätstest basic-minimal | `tests/iDriveSim.Parity.Tests/BasicRhmiParityTests.cs` | lab vs f20-field reject |
| Fixture minimal | `fixtures/rhmi/apps/basic-minimal/description.xml` | ✓ |
| Fixture README | `fixtures/rhmi/apps/README.md` | Music B3 referenziert |

**Wichtige Policy (bewusst):** Im Profil **`lab`** darf `basic-minimal` nach `checkResource` miss weiter **uploaden** — das ist **Sim-Toleranz**, kein F20-Beweis ([Gesamtbericht §7](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-rhmi-gesamtbericht.md)).

---

## 4. Arbeitspakete (Implementierung)

Reihenfolge einhalten: **M1 → M2 → M3** (Desk), dann **M4** (Tests), **M5** (7T), optional **M6** (Golden-Trace).

### M1 — SAS-APP-Leaf → erlaubte RHMI-Digests (`f20-field`)

**Problem:** Die HU prüft SHA-256 der DESCRIPTION/IMAGEDB/TEXTDB gegen die **SAS.Extension** am **APP-Leaf**, nicht nur gegen eine feste `Observed`-Liste. W0 24.12.: Spotify-APP **MATCH** auf ID5; Smartthings **NO_MATCH**.

**Aufgaben:**

1. Neue interne Struktur, z. B. `RhmiSasDigestCatalog` oder Erweiterung von `RhmiResourcePolicy`:
   - Tabellen **pro simuliertem APP-Leaf** (mindestens):
     - `spotify` (Serial 0x5865): alle drei ID5-SHAs + ggf. B3 music-only Hits
     - `smartthings` (0x36A7): nur Smartthings-eigene DESCRIPTION-Digest-Liste (**kein** ID5)
     - `lab-tolerant` (Profil `lab`): bisheriges Verhalten (`AcceptAll` / `B3CacheHit`)
2. **Auswahl des Leaf-Modus** am Stub (ohne echtes PKCS#7-Parsen im Hot-Path reicht zunächlich):
   - Env-Vorschlag: `IDRIVESIM_RHMI_SAS_LEAF=spotify|smartthings|lab`  
     **oder** Ableitung aus SAS-Stub-Modus, wenn `sas_certificate`-Bytes aus Fixture erkannt werden (später).
3. In **`f20-field`**: `AcceptUpload(digest)` und ggf. `Check()` nutzen die Leaf-Tabelle.
4. In **`lab`**: unverändert uploadfähig für `basic-minimal` / E22 (Regression).

**Referenz-Desk:** `idrivelab/tools/rhmi-digest-matrix.py`, Output MATCH/NO_MATCH gegen `assets/secrets/*.p7b`.

**Akzeptanz (Desk):**

- `dotnet test tests/iDriveSim.Parity.Tests -c Release --filter BasicRhmiParityTests` — grün (bestehend).
- Neuer Test: **`F20_field_spotify_leaf_accepts_id5_description_rejects_basic_minimal`**
- Neuer Test: **`F20_field_smartthings_leaf_rejects_id5_description`**

**Dateien (voraussichtlich):** `RhmiResourcePolicy.cs`, `EtchSasStub.cs`, neu `RhmiSasDigestCatalog.cs` (oder ähnlich), `HuProfile.cs` nur wenn Env zentral aufgelöst wird, `docs/ETCH-SAS-STUB.md` Abschnitt RHMI-Autorisierung.

---

### M2 — ID5-Triple (TEXTDB + IMAGEDB) und Cache-Semantik

**Problem:** F20 #34 lädt drei Ressourcentypen; AAIdrive nutzt `setResourceCached` bei Hits ([22.12. Auswertung](lab-results-20261222-basic-7t-idrivesim-tunnel.md)).

**Aufgaben:**

1. Fixtures unter `fixtures/rhmi/apps/id5-spotify-basic-rhmi/`:
   - `description.xml` (92 085 B — kann aus idrivelab APK extrahiert werden: `unzip -p … assets/rhmi/id5/…`)
   - `textdb` + `imagedb` Binärdateien mit korrekten MD5/SHA (siehe `inventory.json`)
   - `README.md` mit Hashes (keine Secrets)
2. `RhmiPartnerDigests` oder dedizierte `Id5SpotifyDigests` Konstanten für TEXTDB/IMAGEDB MD5+SHA.
3. `Observed()` / Leaf-Katalog um TEXTDB/IMAGEDB erweitern (Spotify-Leaf).
4. Stub: **`rhmi_setResourceCached`** explizit (P0.2 SIMULATION-IMPROVEMENT-PLAN) — gleiche Entscheidungslogik wie `checkResource` + `AcceptUpload`.

**Akzeptanz:**

- Paritätstest: volle Kette `rhmi_create` (`lab.idrive.basic.rhmi`) → drei× check miss → drei× set → `initialize` → zweite check-Runde **hit**.
- Optional: `BasicRhmiParityTests` Profil **`id5-spotify-basic-rhmi`** als `[Fact]`.

---

### M2b — Shell-`setData` & Ressourcentypen (Feld 25.12., nach 0.2.15)

**Kontext:** Am F20 liefert Basic 0.2.15 TX auf **447/445/456/455** (#36/#37). Die sichtbare Shell ist **`audioHmiState` 24** ([ID5-DESCRIPTION-MAP](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/ID5-DESCRIPTION-MAP.md)), nicht `toolbarHmiState` 10.

**Aufgaben (Simulator):**

1. **`PhoneMenuProjectionTests` / `RhmiSetDataDecoder`:** Modelle **447, 445, 456, 455** wie heute **458** akzeptieren und in `RhmiMusicState` / Web-Preview spiegeln (Titel, Artist, Cover-Tag).
2. **Strikter Typ (optional `IDRIVESIM_RHMI_STRICT_MODELS=1`):** `setData` mit **JPEG/`IMAGEDATA** auf **`imageIdModel` 465–475** → Etch-Antwort **`MALFORMED`** oder explizite Policy-Ablehnung (F20: 6× `MALFORMED` in #37-Vollexport; Toolbar leer).
3. **`IMAGEID` auf 465–475:** Decoder kennt `RHMIResourceIdentifier` (Stub hat bereits Hilfstexte); Preview zeigt „IMAGEID n“ statt Bild-Bytes.
4. **Playlist 458:** Zwei Wire-Formen dokumentieren und testen:
   - **3-Spalten-Menü** (iDriveSim `Table("Zurück", row)` — schon grün),
   - **10-Spalten `audioHmiState`** (AAIdrive `PlaylistItem` — Referenz-Encoding in idrivelab `protocol/…/RhmiDataTable.kt`).
   Web-Preview muss nicht pixelgenau sein; **String-Extraktion** aus Tabellen (Zeilenlabels) soll mit Fotos konsistent bleiben.

**Akzeptanz:**

- Integrationstest: synthetische Frames aus idrivelab `RhmiImageIdWireTest` / Gradle-Export (IMAGEID 465→154) gegen Stub **`f20-field`** → OK; derselbe Frame mit JPEG auf 465 → Ablehnung/`MALFORMED`.
- Optional: Replay eines verkürzten Ausschnitts aus `run-*-37-99edd24c*.json` (nur `setData`-TX + modelIds).

**Sim liefert hier:** Regression, dass die App die **richtigen Model-IDs** sendet und der Stub **falsche Typen** nicht still schluckt. **Sim liefert nicht:** HU-Spinner, `CONTROLS_WORK`, echte Toolbar-Grafik.

---

### M3 — `rhmi_addActionEventHandler` HU-Strenge

**Feldbeweis:** Ohne `actionId` auf dem Wire → `HU_EXCEPTION` (#27, #30–#32); mit **`actionId=-1`** → OK (#33, #34).

**Aufgaben:**

1. In `EtchSasStub` bei `RhmiAddActionEventHandler`:
   - Wenn **`f20-field`** (oder neues `IDRIVESIM_RHMI_STRICT_HANDLERS=1`): fehlendes `actionId`-Feld → `_result_…` mit **ServiceException** / gleicher Textfamilie wie andere RHMI-Fehler (an bestehende Decoder-Tests anlehnen).
   - Mit `actionId=-1` (oder beliebigem gesetzten Wert): Erfolg wie heute.
2. Profil **`lab`**: default weiter lax (Regression E8/E22), Strict optional per Env.

**Akzeptanz:**

- Unit/Parity-Test mit synthetischem Etch-Call ohne `actionId` → Fehler; mit `-1` → OK.

**Referenz:** iDriveLab `docs/lab-results/lab-results-20261224-f20-basic-0210-e21.md`.

---

### M4 — Golden-Trace & `verify-idrivesim-f20-parity.sh`

**Aufgaben:**

1. Normalisierte JSONL-Sequenz aus F20 **#34** (Bootstrap-Gold) und optional **#36** (Shell-`setData` ohne DEBUG) unter `fixtures/golden/basic-id5-run34-etach.jsonl` / `basic-id5-run36-shell-setdata.jsonl` — Methoden + Outcomes, **keine** rohen Zertifikat-Bytes in Git.
   - Hilfsskript existiert: `scripts/normalize_f20_trace.py` (Vorbild `f20-tunnel-080345.jsonl`; Quelle auch `basic-menu/run-*.json` Timeline).
2. Integrationstest lädt Sequenz gegen Stub **`f20-field`** + **`IDRIVESIM_RHMI_SAS_LEAF=spotify`**.
3. `scripts/verify-idrivesim-f20-parity.sh` um Filter **`BasicRhmiParityTests`** + neue Facts erweitern (README in Script-Kopf).

---

### M5 — Deploy & 7T-Regression (Pflicht vor „fertig“)

Siehe **§6** (Betriebsanleitung). Nach Code-Deploy:

```bash
cd /home/martin/projects/idrivesim
dotnet build -c Release
systemctl --user restart idrivesim-web.service
systemctl --user is-active idrivesim-web.service
```

Dann idrivelab-Skripte (mit frischer APK aus §6.4).

**Akzeptanz 7T:**

| Skript | Erwartung |
|--------|-----------|
| `lab-basic-idrivesim-verify.sh` | **Authentifiziert**, CDS-Events in logcat |
| `lab-basic-idrivesim-rhmi-menu.sh` | `ConnectionDiag` → **`rhmi/ready`** (Default-Profil `id5-spotify-basic-rhmi`) |
| `BASIC_RHMI_PROFILE=basic-minimal …` | weiter **`rhmi/ready`** im **`lab`**-Profil |

Logs archivieren unter `~/idrive-lab/inbox/basic-verify/` (bereits Skript-Default).

---

### M6 — Optional (nach M1–M5)

- E13: `rhmi_onActionEvent` / `rhmi_ackActionEvent` für `basic-vehicle` Aktion 101 am 7T + Fixture
- E22 Debug-RPC: Kettenlauf `rhmi/ready` → SSH → `rhmi_diagnose` ok ([24.12. Sim-SSH-Doku](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261224-basic-7t-0214-sim-ssh-debug.md))
- Web-Preview: ID5-Layout nicht nur Music-Spine-Modelle (P2 SIMULATION-IMPROVEMENT-PLAN)

---

## 5. Definition of Done (Checkliste Agent)

- [ ] M1–M3 implementiert, **`dotnet test`** `iDriveSim.Parity.Tests` + relevante `iDriveSim.Bcl.Tests` grün
- [ ] `RhmiResourcePolicy` / Stub dokumentiert in `docs/ETCH-SAS-STUB.md` oder Kurzabschnitt in diesem Plan (§7 Changelog)
- [ ] Env-Variablen in `docs/F20-FIELD-PARITY.md` oder `docs/environment-inventory.md` ergänzt
- [ ] `idrivesim-web` neu gestartet, **`ss -tln`** zeigt `127.0.0.1:4004–4008` (wenn `IDRIVESIM_TCP_ETCH_TUNNEL=1`)
- [ ] 7T: `lab-basic-idrivesim-verify.sh` + `lab-basic-idrivesim-rhmi-menu.sh` **PASS**, Log-Pfade notiert
- [ ] Kurzbericht: `docs/lab-results-YYYYMMDD-basic-7t-parity-Mx.md` **oder** Abschnitt in bestehendem 22.12.-Bericht verlinkt

**Nicht committen:** `~/idrive-lab/inbox/*`, PKCS#7 außerhalb genehmigter Fixtures, `.env` mit Secrets.

---

## 6. Betriebsanleitung: 7T + iDriveSim + iDrive Basic

### 6.1 Zwei Testwege

| Pfad | Wann | Basic-Verhalten |
|------|------|-----------------|
| **B — myBMW-Tunnel (Pfad B)** | **Standard für Basic** seit 0.2.x | App öffnet `127.0.0.1:400x`, **rohes Etch**; Host: `IDRIVESIM_TCP_ETCH_TUNNEL=1` + `adb reverse` |
| **A — RFCOMM ch6** | iDriveLab-Konsole, AAIdrive Real-BT | Basic nutzt das **nicht** für den Alltags-Sim-Smoke |

Dieser Plan bezieht sich auf **Pfad B**.

### 6.2 Sim vorbereiten (Research-Host `.187`)

1. **Profil:** Standard-Desk **`IDRIVESIM_PROFILE=lab`** (oder leer). Für Ablehnungstests später: `f20-field` + Leaf-Env aus M1.
2. **Tunnel-Listener** in `~/.config/systemd/user/idrivesim-web.service` (Beispiel — live prüfen):

   ```ini
   Environment=IDRIVESIM_TCP_ETCH_TUNNEL=1
   Environment=IDRIVESIM_PEER_ONEPLUS=48:01:C5:6A:4A:1C
   ```

3. Neustart und Prüfung:

   ```bash
   systemctl --user daemon-reload
   systemctl --user restart idrivesim-web.service
   systemctl --user is-active idrivesim-web.service
   for p in 4004 4005 4006 4007 4008; do ss -tln | grep -q "127.0.0.1:$p " && echo "ok $p" || echo "MISSING $p"; done
   ```

4. SAS am Sim für Basic-Smoke: **`IDRIVESIM_F20_SAS_CERT_POLICY=off`** oder Lab-Accept (wie in `lab-basic-idrivesim-verify.sh` Kommentar) — sonst schlägt Login fehl.

Referenz: [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) §4, iDriveLab [DEVELOPER-BASIC.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/basic/DEVELOPER-BASIC.md).

### 6.3 7T anbinden (ADB)

**Bevorzugt USB** für UI-Automation (stabilere `uiautomator`):

```bash
adb devices   # erwarte e095fdd8 device
export ADB_SERIAL=e095fdd8
```

**WLAN** (Port dynamisch, z. B. 40203 am 24.12.):

```bash
# Port finden: nmap -Pn -p 35000-45000 --open 192.168.178.43
# oder: /home/martin/projects/mobile/android-lab/scripts/adb-wlan-connect.sh
adb connect 192.168.178.43:40203
export ADB_SERIAL=192.168.178.43:40203
```

**Pin** für Skript-Unlock: `LAB_DEVICE_PIN` (Default in Skripten **200781**).

**Blocker:**

| Problem | Maßnahme |
|---------|----------|
| `lab.mobile.agent` belegt **18765** | `adb shell am force-stop lab.mobile.agent` vor RHMI-Debug-RPC |
| myBMW fehlt | Paket `de.bmw.connected.mobile20.row` installiert — für `signChallenge` auf dem Phone |
| Nur ein aktiver Etch-Client | `adb shell am force-stop lab.idrive.basic` vor neuem Lauf |
| Tunnel hängt nach Kaltstart | App-Neustart; ggf. USB statt WLAN für ersten `sas/start` |

Detail: iDriveLab `docs/DEVELOPER-LAB-EQUIPMENT.md` (Abschnitt 7T, RHMI-Debug SSH).

### 6.4 iDrive Basic installieren

**Dist bauen** (idrivelab):

```bash
cd /home/martin/projects/idrivelab
./gradlew :app-basic:publishBasicDist
cat ~/idrive-lab/dist/iDriveBasic-debug.version.txt
# Erwartung Dez 2026: **0.2.15 (66)** oder neuer (Shell-Bindings 447/445/456/455)
```

**Installieren:**

```bash
adb -s "$ADB_SERIAL" install -r ~/idrive-lab/dist/iDriveBasic-debug.apk
```

Alternative ohne Gradle: **`http://192.168.178.187:8765/iDriveBasic-debug.apk`** (HTTP-Server in `~/idrive-lab/dist/`) oder iDriveLab **Host → iDrive Basic holen** (im Feld-Handy eher unüblich am 7T).

**myBMW:** muss auf dem 7T installiert sein, **nicht** force-stopen während Tunnel-SAS (im Gegensatz zu RFCOMM-ch6-Tests mit iDriveLab).

### 6.5 `adb reverse` (Pflicht vor jedem Tunnel-Test)

```bash
cd /home/martin/projects/idrivesim
ADB_SERIAL="$ADB_SERIAL" ./scripts/adb-tunnel-reverse.sh
```

Äquivalent manuell: `adb reverse tcp:4004 tcp:4004` … **4008**.

### 6.6 Automatisierte Tests ausführen (idrivelab)

```bash
cd /home/martin/projects/idrivelab
export ADB_SERIAL=e095fdd8   # oder WLAN-Serial
export BASIC_APK=~/idrive-lab/dist/iDriveBasic-debug.apk
export LAB_DEVICE_PIN=200781

# Stufe 1 — nur Verbindung + SAS + CDS
./scripts/lab-basic-idrivesim-verify.sh

# Stufe 2 — RHMI Menü (Display an, ~45–75 s)
./scripts/lab-basic-idrivesim-rhmi-menu.sh

# Regression minimal
BASIC_RHMI_PROFILE=basic-minimal ./scripts/lab-basic-idrivesim-rhmi-menu.sh
```

**Erwartete logcat-Zeilen** (`ConnectionDiag`):

```text
state/AUTHENTICATED
rhmi/ready {app=lab.idrive.basic.rhmi, …}
```

Skript-Logs: `~/idrive-lab/inbox/basic-verify/basic-7t-rhmi-menu-*.log`.

**UI-Hinweis 0.2.13+:** Am **Fahrzeug** zeigt das Menü nur noch **E22** (`id5-spotify-basic-rhmi`). Am **Sim** bleiben weitere Profile per `BASIC_RHMI_PROFILE` wählbar. Scheitert die Profilauswahl mit `FAIL: select a built-in profile first` → manuell **Menü → E22 Referenz → Menüeintrag anmelden** oder Skript-Version aus idrivelab `main` mit E22-Default nutzen.

### 6.7 Optional: RHMI Debug-RPC (0.2.14+)

Nach `rhmi/ready` auf dem Handy: **Einstellungen → RPC → SSH → Debug-Kanal öffnen** (Passwort auf dem Gerät).

Host (Research):

```bash
cd /home/martin/projects/idrivelab
RHMI_DEBUG_PORT=18765 ./scripts/rhmi-debug-cmd.sh 127.0.0.1 "$TOKEN" rhmi_diagnose
```

Token aus `adb logcat -s RhmiDebugChannel:I`. Forward: SSH-Reverse `192.168.178.187:18765` (siehe 24.12. Bericht).

Automation (flaky vom Menü-Tab): `./scripts/lab-basic-rhmi-debug-channel.sh`.

**RAW_ETCH + Toolbar/Playlist (Feld nachgebaut, Desk):** idrivelab `scripts/rhmi-debug-field-battery.sh` (Gradle-Frames aus `RhmiImageIdWireTest`). Am Sim sinnvoll **nach** `rhmi/ready`: prüfen, ob Stub IMAGEID/458-Tabellen annimmt und Preview-Strings aktualisiert — **kein** Ersatz für F20-Fotos.

### 6.8 Was der 7T-Lauf **nicht** beweist

- Grüner **`lab`**-Sim-Lauf ≠ F20-Freigabe für Smartthings-Leaf + ID5-Upload.
- Dafür: Profil **`f20-field`** + Leaf-Env + Desk-Tests M1/M2 oder erneutes F20-Senden (nicht Teil dieses Plans).
- **`rhmi/ready`** + grüne `setData`-TX ≠ **`CONTROLS_WORK`** / kein Spinner (F20 #35/#37 vs #34 — E24/E22).
- **`confirmId=1`**-Semantik und Einzeldruck-Toolbar (**#39**) — Stub kann ACK void-accepten; HU-Reaktion nur am F20.

### 6.9 Wofür iDriveSim **jetzt** (25.12.) schon nützlich ist

| Ebene | Sim kann … | Sim kann **nicht** (F20-only) |
|--------|------------|-------------------------------|
| **SAS / Upload** | Leaf **spotify** vs **smartthings** → `setResource` OK/fail (M1) | APP-Leaf-Extension 1:1 wie HU-PKI |
| **Bootstrap** | `create` → CACHED/Upload → `initialize` → Handler (M2/M3) | Latenz, Cache-Rennen (#26/#27) |
| **7T Pfad B** | AUTH + `rhmi/ready` Smoke vor jedem Feldtag | Parallele myBMW-Produktion am echten F20 |
| **setData-Spine** | Music-Modelle **444–447**, Menü-**458** (3-Spalten), Decoder JPEG/IMAGEID (P1) | 10-Spalten-Playlist-Rendering wie HU |
| **Debug-Infrastruktur** | SSH-RPC `rhmi_diagnose` am laufenden Tunnel | `raw_etch_send`-Wirkung auf echte Widgets |
| **Regression** | `dotnet test`, Golden-JSONL (M4), Replay #36-Shell-TX | Operator-Assistent `SPINNER`/`CONTROLS_WORK` |

**Faustregel:** Sim = **Gatekeeper** für Bytes, Digests und Etch-Outcomes; F20 = **UI/Interaktion** (E22, E24).

---

## 7. Umgebungsvariablen (Kurzreferenz)

| Variable | Werte | Wirkung |
|----------|--------|---------|
| `IDRIVESIM_PROFILE` | `lab` (default), `f20-field` | Resource-Strictness, SAS-Gates |
| `IDRIVESIM_TCP_ETCH_TUNNEL` | `1` | Listener 4004–4008 für Basic/iDriveLab Tunnel |
| `IDRIVESIM_F20_SAS_CERT_POLICY` | `off` / observed / … | Lab-Login vs. F20-Ablehnung |
| `IDRIVESIM_RHMI_STRICT_MODELS` | `1` | Unbekannte `setData`-Modelle → Fehler |
| `IDRIVESIM_RHMI_SAS_LEAF` | **neu (M1)** `spotify` / `smartthings` / `lab` | RHMI-Digest-Whitelist |
| `IDRIVESIM_RHMI_STRICT_HANDLERS` | optional `1` (in **`f20-field`** immer an) | Fehlendes `actionId` auf `rhmi_addActionEventHandler` → `HU_EXCEPTION` |

Vollständiger SAS-Block: [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md).

---

## 8. Desk-Verifikation (ohne Handy)

```bash
cd /home/martin/projects/idrivesim
dotnet test -c Release
dotnet test tests/iDriveSim.Bcl.Tests -c Release --filter "FullyQualifiedName~RhmiM2b|FullyQualifiedName~RhmiM3"
dotnet test tests/iDriveSim.Parity.Tests -c Release --filter BasicRhmiParityTests
./scripts/verify-idrivesim-f20-parity.sh   # nach M4 erweitert
```

---

## 9. Index — alle Referenzdateien

### idrivesim (dieses Repo)

- `src/iDriveSim.Bcl/Etch/EtchSasStub.cs`
- `src/iDriveSim.Bcl/Etch/RhmiResourcePolicy.cs`
- `src/iDriveSim.Bcl/Etch/RhmiPartnerDigests.cs`
- `src/iDriveSim.Bcl/Etch/MusicRhmiSpine.cs`
- `src/iDriveSim.Hosting/HuProfile.cs`
- `tests/iDriveSim.Parity.Tests/BasicRhmiParityTests.cs`
- `fixtures/rhmi/apps/`
- `scripts/adb-tunnel-reverse.sh`
- `scripts/verify-idrivesim-f20-parity.sh`

### idrivelab

- `scripts/lab-basic-idrivesim-verify.sh`
- `scripts/lab-basic-idrivesim-rhmi-menu.sh`
- `scripts/lab-basic-rhmi-debug-channel.sh`
- `scripts/rhmi-debug-field-battery.sh` (RAW_ETCH Frames; Feld-Replay Desk)
- `protocol/…/RhmiDataTable.kt`, `RhmiResourceWire.kt` (Referenz-Playlist/IMAGEID-Wire)
- `scripts/lab-basic-idrivesim-accept-025.sh`
- `tools/rhmi-digest-matrix.py`
- `app-basic/src/main/assets/rhmi/id5/`
- `app-basic/src/main/assets/secrets/`
- `docs/DEVELOPER-LAB-EQUIPMENT.md`
- `docs/basic/RELEASE-CHECKLIST.md`
- `docs/lab-results/lab-results-20261224-rhmi-gesamtbericht.md`

---

## 10. Changelog dieses Plans

| Datum | Änderung |
|-------|----------|
| 2026-12-25 | Erstellt aus RHMI-Gesamtbericht 24.12., Bestand 22.12. idrivesim-Bericht, 7T-SSH-Debug |
| 2026-12-25 (abend) | §3.5 Feldbeweise #35–#37, **M2b** Shell/Typen/458, §6.9 Sim-Nutzen, 0.2.15 Dist, Golden #36 |
| 2026-12-25 (nacht) | **M2b** umgesetzt: `ModelAlbumArtSmall` 455, Toolbar **IMAGEID** 465–475, JPEG→`MALFORMED`, `RhmiM2bShellSetDataTests` |
| 2026-12-25 (nacht) | **M3** umgesetzt: `IDRIVESIM_RHMI_STRICT_HANDLERS`, `RhmiM3ActionHandlerTests`, Gradle-Wire-Parität 465→154 |
| 2026-12-25 (spät) | **M4** Golden #34/#36, `RhmiSasDigestCatalog`/`SAS_LEAF`, `verify-idrivesim-f20-parity.sh` erweitert |
| 2026-12-25 (spät) | **M5** `deploy-and-verify-basic-parity.sh`, idrivelab `lab-basic-parity-m5.sh`, Desk-Bericht idrivelab |