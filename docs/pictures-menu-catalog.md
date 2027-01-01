# Pictures-Katalog & Menü-Mapping (F20 / Entry Evo)

**Stand:** 2026-12-10  
**Evidence:** 53 Dateien unter `Pictures/` (HU-Fotos + AAIdrive-Screenshots)  
**Ziel:** Screen-IDs zuordnen, Lücken für `iDriveSim` benennen, Fahrzeug-/HMI-Fakten für das Profil `bmw/f20-hs` festhalten.

## Fahrzeug- und HMI-Fakten (AAIdrive, Feldstand 2026-12-10)

Quellen: `Pictures/aaidrive-fahrzeuginformationen-uebersicht.jpg`, `aaidrive-fahrzeug-meta-f20.jpg`, `aaidrive-fahrzeugdatenbericht-hmi-kontext.jpg`, HU `software-update-aktuelle-version.jpg`.

| Merkmal | Wert |
|--------|------|
| Baureihe / `vehicle.type` | **F20** (1er, 5-Türer) |
| Produktion | 07.2017 (`vehicle.productiondate`) |
| Land | Deutschland |
| Bordnetz | `pl7` |
| VIN (gekürzt im HU) | Synthetic **WBATESTSIM0000001** / HU-Anzeige `VSIM0001` |
| Kilometerstand | ~144 466 km |
| iDrive-Anzeige Typ | **BMW ID6L** (`hmi.type`) |
| Software (HU) | EntryEvo **ID5_2111** Build 24 (2021-10-14); Telefon **TT-002.162.001**, Media **MT-002.162.001** |
| Auflösung (gemeldet) | **800×480** (`hmi.display-width` / `height`) |
| Lenkung | links (`iva_TC_TYPE_STEERING_LEFT` / `type_steering: left`) |
| Navigation (`navi` / `map`) | **false** (kein Navi-Menü erwarten) |
| Lab-Geräte | OnePlus 12, iPhone, BT-Analyzer-Phone, PiDrive |

**Telemetrie (Beispiel idle, Sport):** Motor/Öl ~67–68 °C, Tank 11 l / Reichweite 187 km, Batterie 38 %, Innen ~20 °C, Außen ~5 °C, RPM ~831, Gang 0.

Die Roh-Keys im AAIdrive-„Fahrzeugdatenbericht“ (`engine.*`, `driving.*`, `sensors.*`, `controls.*`, `climate.*`, `entertainment.*`, `hmi.graphicalContext`) eignen sich als **Zielschema** für `HuRuntimeState` / Diagnostics — nicht 1:1 kopieren, aber Namen und Einheiten als Contract-Vorlage nutzen.

## Benennungsschema

| Präfix | Bedeutung |
|--------|-----------|
| *(kein Präfix)* | Native HU-Screens (Listen, Kacheln, Dialoge) |
| `spotify-` / `audible-` / `bluetooth-` | App- oder Quellen-spezifische HU-Ansichten |
| `aaidrive-` | Android-App (Referenzdaten, Capabilities, kein Pixel-Parity-Ziel) |
| `media-` / `kommunikation-` / `mein-fahrzeug-` | Bereich im Screen-Baum |

Alte Namen `IMG*.jpg` und `Screenshot_*.jpg` wurden in dieses Schema überführt.

## Screen-Baum (erweitert, mit Bildzuordnung)

Legende: **SIM** = in `ScreenIds` / `HuRuntime` heute projectierbar; **FEHL** = noch kein ScreenId-Slice.

```
home.tiles                                    SIM  (+ Fotos Nov/Dez)
├── media.* (Tile Media/Radio)
│   ├── media.sources                         SIM  media-radio-quellen-*.jpg, media-apps-liste.jpg
│   ├── media.fm.stations                     SIM  fm-senderliste-*, fm-antenne-fergie-*
│   ├── media.now-playing                     SIM  fm-antenne-*, bluetooth-*-now-playing
│   ├── media.devices                         SIM  mobile-geraete-*, media-radio-geraete-und-menu.jpg
│   ├── bluetooth.new-device-hint             SIM  neues-geraet-hinweis-alle-trennen.jpg
│   ├── bluetooth.connecting                  SIM  bluetooth-verbindung-wird-aufgbaut.jpg
│   ├── bluetooth.media / track list          SIM  bluetooth-oneplus12-trackliste.jpg
│   ├── media.apps                            FEHL media-apps-liste.jpg (Audible, BT, Spotify✓, YouTube)
│   ├── media.sound (Klang)                   FEHL (nur Footer-Label auf älteren Fotos)
│   └── media.customize-menu                  FEHL
│   ├── spotify.*                             SIM  spotify-* (Teilset; Browse-Subliste vorhanden)
│   ├── audible.*                             FEHL audible-* (gleiches App-Shell-Muster wie Spotify)
│   └── youtube.*                             SIM  (Shell; weniger Fotos)
├── communication.root                        SIM  kommunikation-kontakte-menue.jpg
│   └── communication.dial                    FEHL kommunikation-nummer-waehlen.jpg (Radial-Layout)
├── connecteddrive.tile                       FEHL (nur Kachel connecteddrive-mein-fahrzeug.jpg)
├── vehicle.root (Mein Fahrzeug)              FEHL mein-fahrzeug-root-menue.jpg
│   ├── vehicle.settings                      FEHL fahrzeugeinstellungen-liste.jpg
│   ├── vehicle.idrive-settings               FEHL idrive-einstellungen-*.jpg
│   │   └── vehicle.software-update           FEHL software-update-*.jpg
│   ├── vehicle.home-tile-content             FEHL inhalte-hauptmenue-mein-fahrzeug.jpg
│   ├── vehicle.driver-profiles               FEHL fahrerprofile-liste.jpg
│   ├── vehicle.status                        FEHL fahrzeugstatus-reifendruck.jpg (+ Icon-Rail)
│   ├── vehicle.tech-demo                     FEHL technik-erleben-liste.jpg
│   ├── vehicle.trip-computer                   FEHL fahrinfo-bordcomputer-menue.jpg
│   └── vehicle.manual                        FEHL betriebsanleitung-menue.jpg
├── messages.empty                            FEHL (Kachel; mitteilungen-keine.jpg)
└── aaidrive.injected (AAIdrive-Menüpunkt)    FEHL aaidrive-hu-detaillierte-fahrzeuginformationen.jpg
```

**App-Shell-Doppelmodus (FIELD):** Dieselbe Spotify-/Audible-Logik erscheint als **Icon-Rail links** (z. B. `spotify-now-playing-icon-rail-aktiv.jpg`) und als **textuelle Apps-Liste** (`spotify-apps-menue.jpg`, `audible-apps-menue.jpg`). Simulator sollte beide Layouts unter `layout: app-shell` mit `presentation: icon-rail | list-menu` abbilden.

## Vollständiger Dateikatalog

### Home & ConnectedDrive

| Datei | ScreenId (Ziel) | Inhalt |
|-------|-----------------|--------|
| `media-radio-kommunikation.jpg` | `home.tiles` | Kacheln Media/Radio + Kommunikation |
| `connecteddrive-mein-fahrzeug.jpg` | `home.tiles` | Kacheln ConnectedDrive + Mein Fahrzeug |
| `mitteilungen-keine.jpg` | `home.tiles` / `messages.empty` | Mitteilungen „0“ |
| `idrive-controller.jpg` | — | Hardware-Mapping (siehe `ui-navigation.md`) |

### Media / Radio / Bluetooth

| Datei | ScreenId | Inhalt |
|-------|----------|--------|
| `media-radio-quellen-gespeicherte-sender.jpg` | `media.sources` | Gespeicherte Sender, FM, AM, CD, OnePlus 12, PiDrive |
| `media-radio-quellen-fm-pidrive.jpg` | `media.sources` | FM, hu-probe (USB), PiDrive |
| `media-radio-screen-mirroring-auswahl.jpg` | `media.sources` | Screen Mirroring, Spotify, YouTube |
| `media-radio-geraete-und-menu.jpg` | `media.sources` | BT-Geräte im Footer + Menü anpassen |
| `fm-antenne-fergie-big-girls-dont-cry.jpg` | `media.now-playing` | FM Now Playing |
| `fm-senderliste-antenne-breakfast-at-tiffanys.jpg` | `media.fm.stations` | Senderliste + Metadaten |
| `mobile-geraete-neues-geraet-verbinden.jpg` | `media.devices` | Mobile Geräte |
| `neues-geraet-hinweis-alle-trennen.jpg` | `bluetooth.new-device-hint` | Hinweisdialog |
| `bluetooth-verbindung-wird-aufgbaut.jpg` | `bluetooth.connecting` | Kopplung |
| `bluetooth-oneplus12-trackliste.jpg` | `bluetooth.media` | Trackliste + Shuffle aktiv |
| `bluetooth-oneplus12-now-playing.jpg` | `bluetooth.media` | Now Playing (generisches BT-Artwork) |
| `media-apps-liste.jpg` | `media.apps` | Apps: Audible, Bluetooth, Spotify, YouTube |

### Spotify (bereits teilweise SIM)

| Datei | ScreenId | Inhalt |
|-------|----------|--------|
| `spotify-now-playing-tenacious-d-rize-of-the-fenix.jpg` | `spotify.now-playing` | ältere Session |
| `spotify-now-playing-halestorm.jpg` | `spotify.now-playing` | Now Playing |
| `spotify-now-playing-icon-rail-aktiv.jpg` | `spotify.now-playing` | Icon-Rail Fokus |
| `spotify-now-playing-mit-statusleiste.jpg` | `spotify.now-playing` | Statusleiste Profil „2“ |
| `spotify-apps-menue.jpg` / `spotify-apps-menue-aktuelle-wiedergabe.jpg` | `spotify.apps` | Textmenü |
| `spotify-suche-ausgewaehlt.jpg` | `spotify.apps` | Suche markiert |
| `spotify-durchsuchen-menue.jpg` | `spotify.browse` | Suche, Filter, Bibliothek |
| `spotify-aktionen-menue.jpg` | `spotify.actions` | Repeat, Like, Shuffle, Radiostation |
| `audible-now-playing.jpg` | `audible.now-playing` | Hörspiel/Kapitel |
| `audible-now-playing-icon-rail.jpg` | `audible.now-playing` | Icon-Rail |
| `audible-apps-menue.jpg` | `audible.apps` | Apps-Liste (ohne Shuffle-Zeile) |
| `audible-aktionen-menue.jpg` | `audible.actions` | ±30 s, Lesezeichen (Rohlabel `Skip Backward_*` FIELD) |

### Kommunikation

| Datei | ScreenId | Inhalt |
|-------|----------|--------|
| `kommunikation-kontakte-menue.jpg` | `communication.root` | Kontakte, Letzte Anrufe, … |
| `kommunikation-nummer-waehlen.jpg` | `communication.dial` | Radial-Tastatur |

### Mein Fahrzeug & Einstellungen (neu, überwiegend FEHL)

| Datei | ScreenId | Inhalt |
|-------|----------|--------|
| `mein-fahrzeug-root-menue.jpg` | `vehicle.root` | 6 Einträge (Einstellungen, Profile, Status, …) |
| `fahrzeugeinstellungen-liste.jpg` | `vehicle.settings` | Außenbeleuchtung, Türen, Fahrmodus, … |
| `idrive-einstellungen-mobile-geraete.jpg` | `vehicle.idrive-settings` | Mobile Geräte, Sprache Deutsch, … |
| `idrive-einstellungen-unterliste.jpg` | `vehicle.idrive-settings` | Klang, Mitteilungen, Software-Update, … |
| `software-update-menue.jpg` | `vehicle.software-update` | Version anzeigen / aktualisieren |
| `software-update-aktuelle-version.jpg` | `vehicle.software-version` | VIN + TT/MT-Versionen |
| `inhalte-hauptmenue-mein-fahrzeug.jpg` | `vehicle.home-tile-content` | Bordcomputer-Varianten (Radio-Buttons) |
| `fahrerprofile-liste.jpg` | `vehicle.driver-profiles` | MARTIN, BMW Fahrer 2/3, Gast |
| `fahrzeugstatus-reifendruck.jpg` | `vehicle.status.tires` | Icon-Rail + 2,5 bar + Fußzeile |
| `technik-erleben-liste.jpg` | `vehicle.tech-demo` | EfficientDynamics, Fahrstilanalyse |
| `fahrinfo-bordcomputer-menue.jpg` | `vehicle.trip-computer` | Bordcomputer / Reise-BC |
| `betriebsanleitung-menue.jpg` | `vehicle.manual` | Kurzanleitung, Suche |
| `aaidrive-hu-detaillierte-fahrzeuginformationen.jpg` | `aaidrive.vehicle-info` | AAIdrive-Telemetrie auf HU |

### AAIdrive Android (Referenz, nicht Web-UI-Ziel)

| Datei | Zweck |
|-------|--------|
| `aaidrive-fahrzeuginformationen-uebersicht.jpg` | UI-Übersicht + Live-Werte |
| `aaidrive-fahrzeugdatenbericht-effizienz.jpg` | Verbrauch, Fahrmodus-Sterne, erste JSON-Keys |
| `aaidrive-fahrzeugdatenbericht-engine.jpg` | `engine.*`, `controls.*`, `climate.*` |
| `aaidrive-fahrzeugdatenbericht-hmi-kontext.jpg` | `entertainment.*`, GPS, **`hmi.graphicalContext`** (Menu Media/Radio) |
| `aaidrive-fahrzeug-faehigkeiten-hmi.jpg` | HMI-Typ, Display, `iva_*` Feature-Flags (Anfang) |
| `aaidrive-fahrzeug-faehigkeiten-iva-ent.jpg` | Entertainment-Capabilities (FM/AM/RDS, kein DAB) |
| `aaidrive-fahrzeug-faehigkeiten-iva-hvac-phone.jpg` | HVAC/Sitz/Phone-Flags |
| `aaidrive-fahrzeug-faehigkeiten-iva-tc.jpg` | TC-Flags (Sitze, Dach, Ambientlicht aus) |
| `aaidrive-fahrzeug-meta-f20.jpg` | `vehicle.*` Metadaten, `pia`, `speedlock` |

## Empfehlungen: Menü in iDriveSim erweitern

Priorität nach Impact auf Lab/Bluetooth-Tests und Foto-Parität:

### P0 — ScreenIds & Navigation (Core)

1. **`vehicle.root` + ein Kind (`vehicle.status.tires`)**  
   - Press auf Home-Kachel `home.vehicle` öffnet Liste aus `mein-fahrzeug-root-menue.jpg`; nur **Fahrzeugstatus → Reifendruck** als erster implementierter Leaf mit Layout `icon-rail` (siehe `fahrzeugstatus-reifendruck.jpg`).  
   - Telemetrie aus Profil/AAIdrive-Defaults (2,5 bar, grün).

2. **`communication.dial`**  
   - Neues Layout `dial-pad` (Ring-Items + rechte Recents-Spalte). Kein vollständiger Telco-Stack nötig; Fokus + Zifferneingabe reicht für Controller-Tests.

3. **`media.apps`**  
   - Press auf „Apps“-Zeile oder aus `media.sources` wenn `iva_ENT_GLOBAL_GRAPHIC` gesetzt. Liste wie `media-apps-liste.jpg`; Verzweigung zu bestehenden `spotify.*` / `youtube.*` / `bluetooth.media`; **Audible** als zweites `ConnectedApp`-Template (copy Spotify-Shell).

### P1 — Einstellungen & AAIdrive

4. **`vehicle.idrive-settings` → `vehicle.software-version`**  
   - Statische Zeilen aus `software-update-aktuelle-version.jpg` ins Profil YAML (`profiles/bmw/f20-hs/ui.yaml` o. ä.) — gut für Doctor-/Regression-Screenshots.

5. **`aaidrive.vehicle-info` (optional injiziert)**  
   - Ein Listen-Screen mit Werten aus `HuRuntimeState.Diagnostics` / zukünftig `VehicleSnapshot`; spiegelt AAIdrive-HU-Seite für Paritätstests.

### P2 — Datenmodell & Profil

6. **Capability-gesteuerte `media.sources`**  
   - Aus AAIdrive-Flags: **kein DAB**, **AM/RDS an**, **Screen Mirroring** nur wenn App aktiv. Reduziert „Lab-only“-Zeilen (hu-probe) vs. Operator-Fotos konfigurierbar pro Profil.

7. **`VehicleSnapshot` struct** (Core)  
   - Felder: `fuelLiters`, `fuelRangeKm`, `batteryPercent`, `engineTempC`, `oilTempC`, `interiorTempC`, `exteriorTempC`, `odometerKm`, `vin`, `softwarePhone`, `softwareMedia`.  
   - Befüllung: Defaults im Profil; später aus BCL/Etch wenn gemessen.

8. **`hmi.graphicalContext` Logging**  
   - Bei PhoneBridge: `menuTitle`, `widgetType`, `focusIndex` aus AAIdrive-Screenshots als erwartete Fixture für Integrationstests (`fixtures/ui/graphical-context-media-radio.json`).

### P3 — Web-Preview

9. **Layouts in `preview.js`:** `icon-rail`, `dial-pad`, `vehicle-status`, `dialog` (vorhanden).  
10. **Statusleiste:** Profil-Badge „2“, Quelle (Spotify/Audible/BT) wie auf Fotos ab Dez 2026.

### Bewusst zurückstellen

- **ConnectedDrive-Innenseiten**, **Betriebsanleitung-Inhalt**, **Fahrerprofil-Editor**, **Fahrzeugeinstellungen** (Beleuchtung, …) — UI-Stub reicht (eine Listenzeile + „nicht simuliert“), bis Protokoll-Bedarf besteht.  
- **Navi** (`navi: false`) — kein Menüzweig anlegen.

## Nächste konkrete Schritte im Repo

1. `ScreenIds.cs` um `VehicleRoot`, `VehicleStatusTires`, `CommunicationDial`, `MediaApps`, `AudibleRoot` (+ Spotify-Spiegel) erweitern.  
2. `FakeHomeTileProvider` / `HuRuntime.Navigate` — Press `home.vehicle` → `vehicle.root`.  
3. `profiles/bmw/f20-hs/profile.yaml` — Block `ui:` mit VIN, SW-Versionen, Capabilities (Auszug aus AAIdrive-Screenshots).  
4. `docs/ui-navigation.md` Abschnitt 1 durch Verweis auf dieses Dokument ergänzen (Baum nicht duplizieren).

## Siehe auch

- `docs/ui-navigation.md` — Controller-Semantik, Stack-Modell  
- `docs/ui-evidence.md` — FIELD / INFERENCE / UNKNOWN  
- `Pictures/` — alle Referenzpixel