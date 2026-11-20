# UI Concept — BMW NBT Evo ID6 Simulator

**Status:** Architecture baseline (analysis only)  
**Date:** 2026-11-19  
**Scope:** Documentation. No WebUI rewrite in this step.

## 1. Zielbild

iDriveSim liefert zwei eng verbundene, klar getrennte Oberflächen:

| Bereich | Zweck |
|---------|--------|
| **HU-Simulation** | Authentische NBT-Evo-ID6-Screen-Struktur, iDrive-Navigation, Media/Radio, Bluetooth, ConnectedDrive, Fahrzeugstatus, Mitteilungen — gespeist aus Runtime-Zustand |
| **Debug / Diagnostics** | Beobachtbare Protokoll- und State-Diagnose: HuState, State Machine, BCL/Etch/RHMI, Transport/RFCOMM, Events, Evidence, ImplementationStatus |

Die WebUI erzeugt **keine** fachliche Wahrheit. Wahrheit liegt in der HU Runtime (und darunter in Protokoll-/Adapterquellen).

```
REAL WORLD / FIXTURES
         │
  ┌──────┴──────┐
  │             │
BCL/Etch/     Bluetooth/
RFCOMM/RHMI   Media/Radio/Vehicle
  │             │
  └──────┬──────┘
         ▼
   ┌─────────────┐
   │ HU Runtime  │  HuState (Teilzustände) · Navigation · Session · StateMachine
   └──────┬──────┘
          │
   ┌──────┴──────┐
   ▼             ▼
ScreenModel   Diagnostics Projection → DiagnosticEvent
   │             │
   ▼             ▼
HU WebUI      Debug WebUI
```

## 2. Ist-Lage (Repository)

| Aspekt | Befund |
|--------|--------|
| Backend | C# / .NET 8 (`global.json` SDK 8.0.428), Solution `iDriveSim.sln` |
| Protokoll | BCL + Etch/SAS lab stub getestet; BlueZ Host-Bridge; CLI |
| Web | `iDriveSim.Web`: Minimal API `/`, `/health`, `/doctor`; `EnableWebUi = false`; **kein** Frontend (`wwwroot`/React/Svelte/Blazor fehlen) |
| Fotos | `Pictures/` — 7 FIELD-Referenzfotos (Commit `0876a8c`) |
| UI-Doku bisher | `docs/notes-ui-and-port.md` (Port 38304, deferred) |

Siehe `protocol-boundaries.md` und `implementation-plan.md` für Gap-Liste und Schutzregeln.

## 3. Screen Inventory

Nur Screens, die durch Fotos oder Code belegt sind. Unbelegtes bleibt UNKNOWN und wird nicht als fertige Funktion verkauft.

### 3.1 Belegt (FIELD — `Pictures/`)

| Screen-ID (Vorschlag) | Layout | Evidence |
|-----------------------|--------|----------|
| `home.tiles` | Horizontale Kachel-Carousel | `media-radio-kommunikation.jpg`, `connecteddrive-mein-fahrzeug.jpg`, `mitteilungen-keine.jpg` |
| `media.devices` | Vertikale Geräte-/Optionsliste | `media-radio-geraete-und-menu.jpg` |
| `media.sources` | Vertikale Quellenliste | `media-radio-quellen-fm-pidrive.jpg`, `media-radio-quellen-gespeicherte-sender.jpg`, `media-radio-screen-mirroring-auswahl.jpg` |
| `media.now-playing` | Metadatenansicht (Header = Quelle/Gerätename) | `fm-antenne-fergie-…jpg`; BT: Operator (Header = z. B. BT-Analyzer-Phone) |
| `media.fm` / Senderliste | FM Now-Playing + Senderliste | `fm-antenne-fergie-…jpg`, `fm-senderliste-…jpg` |
| `communication.root` | Kommunikation Liste | `kommunikation-kontakte-menue.jpg` |
| `spotify.root` / `spotify.now-playing` | Spotify mit **linker** App-Leiste | `spotify-apps-menue.jpg`, `spotify-suche-ausgewaehlt.jpg`, `spotify-now-playing-…jpg` |
| `bluetooth.connecting` | Dialog „Verbindung wird aufgebaut…“ | `bluetooth-verbindung-wird-aufgbaut.jpg` |
| Pairing / Geräte | „Neues Gerät…“ Hinweise | `mobile-geraete-neues-geraet-verbinden.jpg`, `neues-geraet-hinweis-alle-trennen.jpg` |
| Controller (Hardware) | MEDIA/MENU/COM/BACK/OPTION + Dreh/Druck/Left/Right | `idrive-controller.jpg` |

### 3.1b Navigation / Katalog-Fakten (Operator + Fotos, 2026-11-20)

| Fakt | Klassifikation |
|------|----------------|
| **MENU** (Start) → `home.tiles` Kachelansicht | FIELD (Operator) |
| Kachel-Reihenfolge **links→rechts:** Media/Radio → Kommunikation → ConnectedDrive → Mein Fahrzeug → Mitteilungen | FIELD (Operator; Fotos decken Ausschnitte ab) |
| `hu-probe` = verbundenes **USB**-Gerät; Icon = USB-Symbol (Foto-Baseline) | FIELD (`quellen-fm-pidrive` + Operator) |
| **idrivesim Lab-Liste (aktuell):** FM, AM, CD, BT-Analyzer-Phone, OnePlus 12, danach Menü: Klang, Mobile Geräte verwalten, Menü anpassen | FIELD (Operator 2026-11-20; Footer auch in `geraete-und-menu.jpg`) |
| Foto-Baseline Quellen: Gespeicherte Sender, FM, AM, CD, hu-probe, PiDrive | FIELD |
| **Mit AAIdrive verbunden:** Media/Radio wie echte HU — CD → OnePlus → Screen Mirroring → Bluetooth → Spotify → YouTube | FIELD (`media-radio-screen-mirroring-auswahl.jpg`); Lab: `AaidriveConnected` |
| Spotify hat **eigenes Menü links** (Apps / Durchsuchen / Aktuelle Wiedergabe / …) über Now-Playing | FIELD (`spotify-*.jpg`) |

### 3.2 Teilweise / Enum-Namen ohne Screen-Evidence

Bestehendes `HuState`-Enum enthält u. a. `ConnectedApps`, `Phone`, `Navigation`.  
ConnectedDrive- / Fahrzeug-Innenseiten und volle Navigation-Map: noch UNKNOWN → nicht als fertige Screens verkaufen.

### 3.3 Später / unbekannt

- FM/AM/CD Detailplayer-Verhalten über die Senderliste hinaus
- „Klang“, „Menü anpassen“ Innenseiten (Mobile Geräte: Partial via `media.devices`)
- Option-Menü-Inhalte / Long-Press
- YouTube-Innenseite (nur Listeneintrag belegt)

Details: `ui-evidence.md`, `ui-navigation.md`.

## 4. Layout-Anatomie (aus Fotos)

Abgeleitete visuelle Prinzipien (FIELD, keine Pixelkopie):

- Dunkler Hintergrund (Charcoal/Schwarz), helle Typografie
- Rote Hervorhebung der Auswahl (Balken bei Listen, Header bei Kacheln)
- Statusbereich oben rechts: z. B. `ANTENNE`, Uhrzeit
- Layout-Typen: **Tile-Carousel** (Home), **List** (Quellen/Geräte), **Dialog** (Bluetooth-Verbindung)
- Seitliche rote Chevrons `<` / `>` für Back/Weiter bzw. horizontales Scrollen
- Große, gut erkennbare Controller-Fokussierung

## 5. Komponentenmodell (WebUI)

Vorgeschlagen, noch nicht implementiert:

| Komponente | Rolle |
|------------|--------|
| `HuShell` | Rahmen: Statusleiste, aktiver Screen, Mode HU vs Debug |
| `ScreenRenderer` | Rendert generisches `ScreenModel` (layout-gesteuert) |
| `TileCarousel` | Home-Kacheln |
| `MenuList` | Dynamische `MenuItem[]` |
| `DialogScreen` | Modale Zustände (z. B. BT connecting) |
| `ControllerPad` | Soft-Buttons für ControllerAction (Debug/Lab) |
| `DebugPanel` | STATE / EVENTS / TRANSPORT / SESSION |

Frontend erzeugt keine Domain-Daten; es konsumiert `ScreenModel` / `DiagnosticModel` und sendet Commands.

## 6. UI- / Debug-Trennung

| HU-Bereich | Debug-Bereich |
|------------|---------------|
| Keine BCL-Frame-Zähler, keine Etch-Hashes | Voller Diagnostics-Stream |
| Keine Evidence-Badges im Normalbetrieb (optional dezent) | Evidence + ImplementationStatus sichtbar |
| Authentische Labels („Keine Mitteilungen.“) | State Machine, Transitions, PayloadSummary |

Gemeinsame Quelle: HU Runtime → Events → Projection. Kein `console.log` als Diagnostics-Ersatz.

## 7. Technologieentscheidung (Frontend)

| Option | Bewertung |
|--------|-----------|
| Bestehendes Frontend | **Keins** vorhanden |
| ASP.NET Minimal API + separates SPA | Passt zu `iDriveSim.Web` Port 38304 |
| **Svelte + TypeScript** | Leichtgewichtig, gut für Screen-Renderer; kein Repo-Konflikt |
| **React + TypeScript** | Ebenfalls geeignet; Team-/Ökosystemfrage |
| Blazor | Möglich, aber kein bestehender Blazor-Code; nicht priorisieren |

**Empfehlung:** C#/.NET Backend behalten. Frontend neu als TypeScript-SPA (Svelte bevorzugt, sofern kein Team-Zwang zu React). Hosting über `iDriveSim.Web` (static files + API + später WS). Entscheidung final bei Implementierungsfreigabe festhalten (ADR).

## 8. MVP-Screens (nach Freigabe, nicht in diesem Auftrag)

1. Home Tile-Ausschnitt (Media/Radio + Kommunikation oder ConnectedDrive + Mein Fahrzeug)
2. Media Quellenliste (dynamische Items inkl. FM aktiv, PiDrive, hu-probe)
3. Bluetooth-Geräteliste / Connecting-Dialog
4. Mitteilungen-Kachel (count=0)
5. Debug: STATE + EVENTS (minimal)

## 9. Verwandte Dokumente

- `ui-evidence.md` — Bildkatalog
- `ui-navigation.md` — Screen Tree & Controller
- `ui-state-model.md` — HuState / ScreenModel
- `ui-debug-concept.md` — Debug-Tab
- `diagnostics-model.md` — Event-/Evidence-Modell
- `protocol-boundaries.md` — C#-Grenzen
- `implementation-plan.md` — Phasen & nächster Schritt
