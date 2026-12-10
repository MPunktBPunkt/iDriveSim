# UI Navigation Model

**Status:** Concept + Phase-2 slice (`media.sources` via `HuRuntime`)  
**Date:** 2026-11-19 (updated 2026-12-10)

**Erweiterter Bild-Katalog & F20-Baum:** siehe `docs/pictures-menu-catalog.md` (Dez 2026 HU + AAIdrive Screenshots).

**Phase-2 list edge:** Clamp at first/last selectable item (no wrap). Simulator assumption — BMW wrap UNKNOWN. See `ui-state-model.md`.

## 1. Screen Tree (belegt / inferiert)

Der erweiterte Baum (Mein Fahrzeug, Nummer wählen, Apps, Audible, Mitteilungen) steht in `docs/pictures-menu-catalog.md` und wird hier nicht wiederholt. Die Zeilen unten bleiben die ältere Media-/Home-Skizze.

```
home.tiles                          [FIELD — MENU; Reihenfolge L→R Operator]
│   Media/Radio → Kommunikation → ConnectedDrive → Mein Fahrzeug → Mitteilungen
├── media.radio                     [FIELD — Tile + Listen]
│   ├── media.sources / media list  [FIELD — eine Media/Radio-Liste]
│   │   Lab (idrivesim): FM, AM, CD, BT-Analyzer-Phone, OnePlus 12
│   │       └── footer: Klang, Mobile Geräte verwalten, Menü anpassen
│   │   Foto-Baseline: Gespeicherte Sender… hu-probe (USB)… PiDrive
│   │   + AAIdrive: Screen Mirroring, Bluetooth, Spotify → spotify.*, YouTube
│   ├── media.fm.stations           [FIELD — Press FM]
│   │     Artist / Song Zeilen, dann Senderliste
│   ├── media.now-playing           [FIELD — Metadatenansicht]
│   │     Press BT-Peer → HU connect/pair wenn nah; Header = Gerätename
│   ├── media.devices               [FIELD — Mobile Geräte verwalten]
│   │   ├── Neues Gerät verbinden → bluetooth.new-device-hint
│   │   ├── connected peer (Foto: OnePlus 12 + Caps)
│   │   └── Bekannte Geräte → peers; Press → bluetooth.connecting
│   ├── media.sound (Klang)         [FIELD label; Detail UNKNOWN]
│   └── media.customize-menu        [FIELD label; Detail UNKNOWN]
├── communication.root              [FIELD — Kontakte / Letzte Anrufe / …]
├── connecteddrive                  [FIELD — Tile; Innenseiten UNKNOWN]
├── vehicle (Mein Fahrzeug)         [FIELD — Tile Metrics; Detail UNKNOWN]
└── messages (Mitteilungen)         [FIELD — Empty State; Non-empty UNKNOWN]

spotify.root / spotify.now-playing  [FIELD]
  linke Leiste: Apps, Durchsuchen, Aktuelle Wiedergabe, Aktionen,
                Zufallswiedergabe…, Zurück  (+ icon-rail Variante)
```

Parent/Child: Listen und Dialoge haben sichtbaren Back-Chevron → Stack-basiert (**INFERENCE**, UI-üblich).  
**MENU** → Stack clear → `home.tiles` (Operator FIELD).

## 2. Navigation Stack (Zielmodell)

Nicht in einzelnen Frontend-Komponenten hardcoden.

```
NavigationState
├── currentScreenId
├── selectedItemId
├── stack[]                 # parent chain
├── activeArea              # home | media | com | dialog | …
└── focusIndex / scrollOffset
```

`HuState` (bestehendes Enum) bleibt **Session-/Grobzustand** der heutigen State Machine; UI-Navigation ist ein **getrennter Teilzustand** (siehe `ui-state-model.md`). Die bestehende Enum-Werte `Media`, `Phone`, … dürfen die Navigation nicht ersetzen.

## 3. Controller Actions

Abgeleitet aus `Pictures/idrive-controller.jpg` (FIELD) und vorhandener Domain-Events.

| Action | Hardware | Bestehendes Event / Code | Status |
|--------|----------|--------------------------|--------|
| `RotateClockwise` | Drehsteller | — | NEEDED |
| `RotateCounterClockwise` | Drehsteller | — | NEEDED |
| `Press` | Knauf drücken | — (nur Screen-Select-Events) | NEEDED |
| `Back` | BACK | `BackPressed` | Partial (Event existiert, kein Screen-Stack) |
| `Menu` | MENU | `MenuPressed` | Partial |
| `Media` | MEDIA | `MediaSelected` | Partial (→ `HuState.Media`, kein ScreenModel) |
| `Com` | COM | `PhoneSelected`? | **Mismatch** — Event heißt Phone; Tile heißt Kommunikation (**INFERENCE**/align) |
| `Option` | OPTION | — | NEEDED; Inhalt UNKNOWN |
| `Left` | Tilt `<` | — | NEEDED (FIELD Markierung) |
| `Right` | Tilt `>` | — | NEEDED |
| `LongPress` | — | — | UNKNOWN — nicht belegen |

### Semantik (Ziel)

| Action | Erwartetes Verhalten |
|--------|----------------------|
| Rotate± | Nächstes/vorheriges **sichtbares** auswählbares Item (Liste) bzw. nächste Kachel (Home) |
| Press | Ausgewähltes Item öffnen / Aktion ausführen |
| Back | Stack pop; auf Home ggf. nichts / Idle |
| Menu | → `home.tiles`, Fokus **Media/Radio** (links); Reihenfolge L→R FIELD |
| Media | → Media/Radio-Bereich (Subscreen sources vs devices — **INFERENCE**) |
| Com | → `communication.root` / Kommunikation-Liste (**FIELD** Foto + Operator) |
| Option | Kontextmenü des aktuellen Screens (**UNKNOWN**) |
| Left/Right | Home: Kachel wechseln; Listen: ggf. Back/Forward (**INFERENCE**) |

## 4. Übergänge

### Bekannt (FIELD)

| Von | Nach | Trigger | Evidence |
|-----|------|---------|----------|
| (Media Liste) | Parent | Back-Chevron sichtbar | Quellen- & Geräte-Fotos |
| Home | benachbarte Tile | Chevrons `<` `>` | Home-Fotos |
| (irgendwo) | Bluetooth connecting | — sichtbar als eigener Screen | Dialog-Foto |
| Controller | Media/Menu/Com/Back/Option | physische Tasten | Controller-Foto |

### Inferiert (INFERENCE)

| Von | Nach | Trigger | Confidence |
|-----|------|---------|------------|
| `home` Media-Tile | `media.*` | Press | medium |
| `media.devices` Gerät | `bluetooth.connecting` | Press | medium |
| `bluetooth.connecting` | vorheriger Screen | Abbrechen / Back | medium |
| Quellenzeile FM | FM-Player | Press | low–medium |
| COM-Taste | `communication` | Com | medium |

### Unbekannt (UNKNOWN)

- Erfolgspfad nach Bluetooth-Verbindung (welcher Screen?)
- OPTION-Inhalte je Screen
- Long-Press
- Exakte Home-Tile-Reihenfolge und Wrap-Verhalten
- Ob Quellen- und Geräte-Liste Geschwister oder verschiedene Einstiege sind

## 5. Mapping zu heutiger `HuStateMachine`

Datei: `src/iDriveSim.Core/State/HuStateMachine.cs`

Heutige Grobzustände (Enum): Boot → Idle → Bluetooth* → SessionNegotiating → BclReady → ConnectedApps/Media/Phone/Navigation → Error/Shutdown.

**Regel:** Session-/Protokoll-FSM und UI-Navigation **nicht vermischen**.  
UI-Navigation läuft parallel als `NavigationState`; Session-FSM bleibt Evidence für Debug (BCL ready etc.).

Risiko: Singleton-`HuStateMachine` in DI (`ServiceCollectionExtensions`) vs. multi-session UI — siehe `protocol-boundaries.md`.
