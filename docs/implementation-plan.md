# Implementation Plan — UI / Runtime / Diagnostics

**Status:** Architecture baseline after Phase-1 analysis (2026-11-19)  
**This commit:** Documentation only — **no** HuState aggregate, ScreenModel, WebSocket, or SPA code.

## 1. Gap-Liste

### EXISTING

```
EXISTING
├── .NET 8 solution / CLI / CI                         ✓
├── BclSessionRunner                                   ✓
├── ITransportConnection + InMemory/Replay/BlueZ       ✓
├── BCL handshake / WD / DEADBEEF semantics            ✓ (tested)
├── Etch/SAS/CDS/RHMI lab stub                         ✓ stub (tested)
├── HuState enum + HuStateMachine + DomainEvent        ✓ experimental
├── SimulatorSession / SessionManager                  ✓
├── EvidenceMetadata + ImplementationStatus            ✓ (FIELD enum value missing)
├── TraceEvent + DoctorReport                          ✓
├── Minimal Web API (/health, /doctor)                 ✓ scaffold
├── Pictures/ HU reference photos (7)                  ✓ FIELD
└── WebUI / ScreenModel / ControllerAction / WS        ✗
```

### NEEDED

```
NEEDED
├── HuRuntimeState (composed Teilzustände)             ?
├── NavigationState + ControllerAction                 ?
├── ScreenModel + MenuItem projection                  ?
├── Diagnostics Projection → DiagnosticEvent           ?
├── EvidenceStatus.Field (or mapping)                  ?
├── Sync ExperimentalFeatureRegistry vs Etch stub      ?
├── Fake providers (BT/Media/Radio/Vehicle/Messages)   ?
├── REST: /api/state, /api/screens, /api/commands      ?
├── WebSocket: /ws/state, /ws/diagnostics              ?
├── HU WebUI (TS SPA)                                  ?
├── Debug WebUI tabs                                   ?
├── JSONL session log / export                         ?
└── Event replay (beyond byte ReplayTransport)         ?
```

### EVIDENCE (UI)

```
EVIDENCE
├── Media/Radio tile + now-playing                     FIELD
├── Kommunikation tile                                 FIELD
├── Quellenliste (FM/AM/CD/hu-probe/PiDrive/…)         FIELD
├── Geräte-/Menüliste                                  FIELD
├── ConnectedDrive + Mein Fahrzeug                     FIELD
├── Mitteilungen empty                                 FIELD
├── Bluetooth connecting dialog                        FIELD
├── Controller buttons + Left/Right                    FIELD
├── FM/AM/CD detail players                            UNKNOWN
├── Option menus / LongPress                           UNKNOWN
└── Full home tile order                               UNKNOWN / INFERENCE
```

## 2. Phasen (aus Gesamtkonzept, angepasst an Repo)

| Phase | Inhalt | Status |
|-------|--------|--------|
| **1** Repository + Evidence-Analyse + Docs | dieser Auftrag | **done (docs)** |
| **2** Zustands- und Ereignismodell (Typen) | HuRuntimeState, ScreenModel, ControllerAction, DiagnosticEvent | next after approval |
| **3** Runtime-Integration | Navigation + Bus; Bcl/Transport reuse | later |
| **4** Fake-/Testdaten | Foto-deterministische Provider | later |
| **5** HU-WebUI | Screen renderer, MVP screens | later |
| **6** Debug-WebUI | STATE/EVENTS/TRANSPORT/SESSION | later |
| **7** Echte Integration | BlueZ + live session | later |
| **8** Replay / Export | JSONL, scenarios | later |

## 3. Empfohlene nächste **kleine** Implementierung

Nach Freigabe — bewusst klein, testbar, ohne SPA:

1. **`HuRuntimeState`** als Aggregate aus Teilzuständen (nicht das bestehende Enum ersetzen)
2. **`ControllerAction`** enum + NavigationState (Stack + selection)
3. **`ScreenModel` / `MenuItem`** records + Projector für **einen** Screen: `media.sources` (Fake provider aus Foto-Labels)
4. **`DiagnosticEvent`** + Projection von `HuStateTransition` / ausgewählten `DomainEvent`s
5. **Ein** WebSocket- oder SSE-Endpoint für State-Snapshot **oder** `GET /api/state` + `WS /ws/diagnostics` Minimalpaar in `iDriveSim.Web`
6. Unit tests in Core (+ optional Web.Tests smoke)

Danach erst Media-Quellen-Ansicht im Frontend — nicht die ganze HU.

## 4. Explizit **nicht** jetzt implementieren

- Vollständige WebUI / Design-System / Pixel-Parität
- Alle Home-Tiles und unbelegten Screens
- Debug Controls (Replay, Export, Scenario picker) — nur spezifiziert
- Rust-Port, neue DB, Microservice-Split
- Änderungen an BCL/Etch Wire-Semantik
- APP_AUTH / volle RHMI-Resource-Store
- Umbenennung von `enum HuState` ohne Migrationsplan

## 5. Offene Entscheidungen

1. Frontend: Svelte vs React (Empfehlung Svelte; Team-Veto möglich)
2. Typname Aggregate: `HuRuntimeState` vs. Enum-Rename
3. `EvidenceStatus.Field` hinzufügen vs. Konvention `Fact`+Source=Pictures
4. Com-Taste → Communication vs. bestehendes `PhoneSelected`
5. Singleton StateMachine vs. per-session Runtime für Web
6. WS vs SSE für erstes Live-Update

## 6. Risiken

Siehe `protocol-boundaries.md` §6. Zusätzlich: Scope-Creep „gleich alles bauen“ nach Foto-Upload — gegensteuern durch Phasen 2-only Freigabe.

## 7. Abhängigkeiten

- Photos: vorhanden unter `Pictures/`
- Protocol stack: stabil, CI-geschützt
- Web scaffold: Port 38304 reserviert
- Leere `docs/adr/`: erste UI-ADR bei Tech-Entscheidung Frontend empfohlen

## 8. Dokumente dieses Schritts

| Datei | Inhalt |
|-------|--------|
| `docs/ui-concept.md` | Zielbild, Inventory, Stack |
| `docs/ui-evidence.md` | Bildkatalog |
| `docs/ui-navigation.md` | Tree, Actions, Transitions |
| `docs/ui-state-model.md` | Teilzustände, ScreenModel |
| `docs/ui-debug-concept.md` | Debug-Tabs, Controls |
| `docs/diagnostics-model.md` | DiagnosticEvent, Evidence |
| `docs/protocol-boundaries.md` | Reuse, Schutz, Risiken |
| `docs/implementation-plan.md` | dieser Plan |

Bestehend ergänzt: `docs/notes-ui-and-port.md`, `README.md` (Verweise).
