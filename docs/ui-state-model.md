# UI State Model

**Status:** Target model (analysis). **Not implemented** in this step.  
**Date:** 2026-11-19

## 1. Architekturprinzipien (verbindlich)

1. **HuState ist zusammengesetzt**, kein monolithisches Bag-Objekt. Fachlich gibt es einen aggregierten Snapshot; intern klare Teilzustände (testbar).
2. **ScreenModel ist keine Wahrheit.** Ableitung aus HuState (+ Provider-Daten):

   ```
   Sources / Session / Navigation
            ↓
         HuState (aggregate snapshot)
            ↓
         ScreenModel
            ↓
           WebUI
   ```

3. Bestehendes `enum HuState` in `src/iDriveSim.Core/State/HuState.cs` bleibt vorerst die **Session-/Grob-FSM**. Neuer UI-Aggregate sollte einen **anderen Typnamen** tragen (Vorschlag: `HuSnapshot` / `HuRuntimeState`), um Kollisionen zu vermeiden — oder das Enum wird später zu `SessionPhaseState` umbenannt (breaking, eigene Freigabe).

## 2. Bestehend im Repository

| Typ | Pfad | Rolle |
|-----|------|--------|
| `enum HuState` | `Core/State/HuState.cs` | Grobzustände inkl. Media/Phone |
| `HuStateMachine` | `Core/State/HuStateMachine.cs` | Allowed transitions + History |
| `HuStateTransition` | `Core/State/HuStateTransition.cs` | Transition record |
| `DomainEvent` | `Core/Events/DomainEvent.cs` | UI/session events |
| `SimulatorSession` | `Core/Session/` | Transport/peer/phase |
| `EvidenceMetadata` | `Core/Evidence/` | Status + Implementation |

**Fehlt:** `ScreenModel`, `MenuItem`, `ControllerAction`, NavigationState, Media/Radio/BT domain models, `DiagnosticEvent`.

## 3. Ziel: Teilzustände → Aggregate

```
HuRuntimeState (aggregate, serialisierbar für API)
├── RuntimeState        mode, uptime, lastUpdate
├── NavigationState     currentScreenId, selectedItemId, stack, activeArea
├── ConnectionState     bluetoothStatus, peer, transport
├── SessionState        sessionId, phase, bcl, etch, rhmi, watchdog
├── MediaState          activeSource, artist, title, album, genre, artwork
├── RadioState          currentStation, sources[], savedStations[]
├── BluetoothState      devices[], activeDeviceId
├── VehicleState        consumption, averageSpeed, profile, status
└── MessagesState       count, items[]
```

Jeder Teilzustand trägt optional `EvidenceMetadata` (nicht nur UI — auch BCL=Implemented vs RHMI=Stub).

## 4. Generische UI-Projektion

### ScreenModel

```
ScreenModel
├── id
├── title
├── subtitle
├── layout            # tile-carousel | list | dialog | …
├── parentScreenId
├── items[]           # MenuItem
├── selectedItemId
├── status            # free-form status line fragments
├── navigationHints   # showBack, showLeft, showRight, …
└── evidence          # optional; Debug darf mehr zeigen als HU
```

### MenuItem

```
MenuItem
├── id
├── label
├── secondaryLabel
├── icon              # logical id, not bitmap path required
├── type              # source | device | action | tile | …
├── status            # e.g. active-source checkmark
├── enabled
├── selectable
├── action            # Controller/command id
├── childScreenId
├── metadata          # provider-specific bag
└── evidence
```

Neue Bluetooth-Geräte, Sender, Quellen, Mitteilungen → Provider aktualisieren State → ScreenModel neu ableiten. **Kein** Frontend-Hardcoding der Item-Listen.

## 5. Domain-Entitäten (dynamisch)

| Typ | Beispiel aus Evidence | Quelle später |
|-----|----------------------|---------------|
| `BluetoothDevice` | OnePlus 12, iPhone, BT-Analyzer-Phone | BluetoothAdapter / Fake |
| `MediaSource` | FM, AM, CD, hu-probe, PiDrive | MediaAdapter |
| `RadioStation` | Gespeicherte Sender (Inhalt UNKNOWN) | RadioAdapter |
| `VehicleStatus` | 5.8 l/100 km, 59.6 km/h | VehicleAdapter / Fake |
| `Notification` | Empty: „Keine Mitteilungen.“ | MessageAdapter |
| `NowPlaying` | Bruce Springsteen / Streets Of Philad… | MediaAdapter |

## 6. ControllerAction

```csharp
// Conceptual — not added in this docs-only step
public enum ControllerAction
{
    RotateClockwise,
    RotateCounterClockwise,
    Press,
    Back,
    Menu,
    Media,
    Com,
    Option,
    Left,
    Right
    // LongPress: UNKNOWN — omit until evidenced
}
```

Runtime: `Apply(ControllerAction)` → mutates NavigationState (+ ggf. Commands an Adapter) → publishes Runtime Event → Diagnostics Projection.

## 7. SessionState vs Protocol

| Feld | Existing | Target |
|------|----------|--------|
| Session id / peer / transport | `SimulatorSession` | reuse / extend |
| BCL phase | `BclSessionState` in Bcl | project into SessionState + Evidence IMPLEMENTED |
| Etch | lab stub | ImplementationStatus Stub/Partial |
| RHMI | Etch void/caps only | Stub; UI darf nicht „RHMI ready“ als FACT zeigen |
| Watchdog | WD echo in BclSessionHandler | surface in Transport/Session diagnostics |

## 8. Fake-/Testprovider (Phase 4 — später)

Deterministische Fixtures aus Foto-Labels:

- Sources: Gespeicherte Sender, FM(active), AM, CD, hu-probe, PiDrive
- Devices: OnePlus 12, iPhone, BT-Analyzer-Phone
- Vehicle: 5.8 / 59.6
- Messages: count 0
- NowPlaying: Springsteen / Streets Of Philadelphia (truncated)

## 9. Explizit nicht in diesem Schritt

- Keine neuen C#-Typen anlegen
- Kein ScreenModel-Code
- Keine Umbenennung von `enum HuState` ohne Freigabe
