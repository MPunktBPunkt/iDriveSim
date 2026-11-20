# UI State Model

**Status:** Phase 2 implemented (vertical slice `media.sources`)  
**Date:** 2026-11-19 (updated)

## 1. Architekturprinzipien (verbindlich)

1. **Aggregat ist zusammengesetzt** (`HuRuntimeState` aus Teilzuständen), kein monolithisches Bag.
2. **ScreenModel ist keine Wahrheit.** Ableitung aus `HuRuntimeState`:

   ```
   Sources / Navigation
            ↓
      HuRuntimeState
            ↓
        ScreenModel
            ↓
          WebUI (later)
   ```

3. Bestehendes `enum HuState` in `src/iDriveSim.Core/State/HuState.cs` bleibt die **Session-/Protokoll-Grob-FSM**. Aggregat-Typname: **`HuRuntimeState`** (nicht `HuSnapshot`).

## 2. Implementierte Typen (Phase 2)

| Typ | Pfad | Rolle |
|-----|------|--------|
| `ControllerAction` | `Core/Navigation/ControllerAction.cs` | Controller-Eingaben (ohne LongPress) |
| `NavigationState` | `Core/Runtime/NavigationState.cs` | Screen, Selection, Stack, Area |
| `MediaState` / `MediaSource` | `Core/Runtime/`, `Core/Media/` | Quellen + ActiveSourceId |
| `FakeMediaSourceProvider` | `Core/Media/FakeMediaSourceProvider.cs` | FIELD-Labels aus Foto |
| `HuRuntimeState` | `Core/Runtime/HuRuntimeState.cs` | Aggregate snapshot |
| `HuRuntime` | `Core/Runtime/HuRuntime.cs` | Apply + project |
| `ScreenModel` / `MenuItem` | `Core/Ui/` | Projektion |
| `MediaSourcesScreenProjector` | `Core/Ui/MediaSourcesScreenProjector.cs` | `media.sources` |

Unverändert: `enum HuState`, `HuStateMachine`, BCL, Transport.

## 3. Teilzustände (Slice)

```
HuRuntimeState
├── LastUpdate
├── NavigationState     currentScreenId, selectedItemId, stack, activeArea, focusIndex
└── MediaState          sources[], activeSourceId, nowPlaying?
```

Später erweiterbar um Connection/Session/Vehicle/Messages ohne Enum-Kollision.

## 4. Aktive Quelle vs. Auswahl

| Konzept | Feld | Darstellung |
|---------|------|-------------|
| Aktive Audio-Quelle | `MediaState.ActiveSourceId` | `MenuItem.Status = "active"` |
| Controller-Auswahl | `NavigationState.SelectedItemId` | `ScreenModel.SelectedItemId` |

Fake-Initialzustand: beide = FM. Nach `RotateClockwise`: Auswahl = AM, aktiv bleibt FM.

## 5. Navigation-Randverhalten (Simulatorannahme)

- **Clamp** am ersten/letzten auswählbaren Eintrag — **kein** Wrap.
- Begründung: BMW Wrap-Semantik **UNKNOWN**; Clamp ist deterministisch und testbar.
- Disabled / `Selectable=false` werden übersprungen.
- Leere auswählbare Liste → `SelectedItemId = null`.

## 6. ScreenModel / MenuItem

Siehe Records in `Core/Ui/`. Projector setzt für `media.sources`:

- Layout `list`, Title `Media/Radio`
- Stabile IDs: `source.fm`, `source.am`, … (nicht nur Label)
- Reihenfolge aus `MediaState.Sources` (Provider), nicht aus dem Projector hardcodiert

## 7. Press → now-playing (Partial, 2026-11-20)

- `Press` auf Quelle (`kind=source`) → `ActiveSourceId` + `media.now-playing`
- Header = Quellenlabel / **BT-Gerätename**; FM-Stub aus FIELD-Foto
- BT: Diagnostic `bt-connect-requested` (HU initiiert Connect/Pair — Lab-Stub, kein echter BlueZ-Call)
- `Press` auf `kind=menu` → noch NotImplemented
- `Back` → `media.sources`

## 8. Bewusste Nicht-Implementierungen

- Echter BT-Pairing-/A2DP-Stack aus der Web-Runtime
- AVRCP-Live-Metadaten; Connecting-Dialog-Zwischenzustand
- Home-Tile-Inhalte (Menu setzt nur Screen-ID)
- LongPress, Option-Menüs, Klang-Innenseiten

## 8. Tests

`tests/iDriveSim.Core.Tests/HuRuntimeMediaSourcesTests.cs` — Initial, Rotate±, Clamp, Dynamic source, Diagnostics order, Active≠Selected, skip non-selectable.
