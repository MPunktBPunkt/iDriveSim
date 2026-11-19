# UI Navigation Model

**Status:** Concept + Phase-2 slice (`media.sources` via `HuRuntime`)  
**Date:** 2026-11-19 (updated)

**Phase-2 list edge:** Clamp at first/last selectable item (no wrap). Simulator assumption — BMW wrap UNKNOWN. See `ui-state-model.md`.

## 1. Screen Tree (belegt / inferiert)

```
home.tiles                          [FIELD — Teilausschnitte]
├── media.radio                     [FIELD — Tile + Listen]
│   ├── media.sources               [FIELD — Quellenliste]
│   │   ├── media.fm                [INFERENCE — Eintrag FM, Detail UNKNOWN]
│   │   ├── media.am                [INFERENCE]
│   │   ├── media.cd                [INFERENCE]
│   │   ├── media.usb (hu-probe)    [FIELD label; Detail UNKNOWN]
│   │   ├── media.pidrive           [FIELD label; Detail UNKNOWN]
│   │   └── media.saved-stations    [FIELD label; Detail UNKNOWN]
│   ├── media.devices               [FIELD — OnePlus 12 / iPhone / …]
│   │   └── bluetooth.connecting    [FIELD — Dialog]
│   ├── media.sound (Klang)         [FIELD label; Detail UNKNOWN]
│   ├── media.manage-devices        [FIELD label; Detail UNKNOWN]
│   └── media.customize-menu        [FIELD label; Detail UNKNOWN]
├── communication                   [FIELD — Tile; Innenseiten UNKNOWN]
├── connecteddrive                  [FIELD — Tile; Innenseiten UNKNOWN]
├── vehicle (Mein Fahrzeug)         [FIELD — Tile Metrics; Detail UNKNOWN]
└── messages (Mitteilungen)         [FIELD — Empty State; Non-empty UNKNOWN]
```

Parent/Child: Listen und Dialoge haben sichtbaren Back-Chevron → Stack-basiert (**INFERENCE**, UI-üblich).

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
| Menu | Stack clear → `home.tiles` |
| Media | → Media/Radio-Bereich (welcher Subscreen: overview vs sources — **UNKNOWN**/INFERENCE) |
| Com | → Kommunikationsbereich (**INFERENCE**) |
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
