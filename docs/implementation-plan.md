# Implementation Plan — UI / Runtime / Diagnostics

**Status:** Phase 4c Debug-Tab draft (2026-11-20)  
**Phase 1:** Architecture docs. **Phase 2:** Core vertical slice. **Phase 3:** DI + REST projection.  
**Phase 4a:** Lab HTML HU preview. **Phase 4c:** Debug tab (STATE + EVENTS polling).

## 1. Gap-Liste

### EXISTING

```
EXISTING
├── .NET 8 solution / CLI / CI                         ✓
├── BclSessionRunner / ITransportConnection / BlueZ    ✓
├── BCL + Etch stub (tested)                           ✓
├── HuState enum + HuStateMachine + DomainEvent        ✓
├── EvidenceMetadata + EvidenceStatus.Field            ✓
├── HuRuntimeState + NavigationState + MediaState      ✓ Phase 2
├── ControllerAction                                   ✓ Phase 2
├── ScreenModel + MenuItem + media.sources projector   ✓ Phase 2
├── DiagnosticEvent + DiagnosticEventCollector         ✓ Phase 2
├── FakeMediaSourceProvider (FIELD labels)             ✓ Phase 2
├── REST: /api/state, /api/screens/current, /api/commands, /api/diagnostics ✓ Phase 3
├── HuRuntime + DiagnosticEventCollector in DI         ✓ Phase 3 (process-wide lab singleton)
├── Minimal Web API (/health, /doctor)                 ✓
├── Lab HTML: HU preview `media.sources`               ✓ Phase 4a (`wwwroot/`)
├── Lab HTML: Debug tab STATE + EVENTS (poll)          ✓ Phase 4c draft
├── SessionEventLog JSONL (CLI listen --log-dir)       ✓ (separate from Web diagnostics)
└── Pictures/ HU reference photos                      ✓
```

### NEEDED (Phase 4+)

```
NEEDED
├── More fake providers (BT/Vehicle/Messages)          ?
├── WebSocket / SSE live updates                       ?
├── TRANSPORT / SESSION panels (bridge + BCL counters) ?
├── Wire SessionEventLog / BCL traces into Debug UI    ?
├── Per-session HuRuntime (multi-client)               ?
├── Sync ExperimentalFeatureRegistry vs Etch stub      ?
├── JSONL / Replay / Export controls in UI             ?
└── BCL DomainEvent → DiagnosticEvent projection       ?
```

## 2. Phasen

| Phase | Inhalt | Status |
|-------|--------|--------|
| **1** Analysis + docs | done | ✓ |
| **2** Domain/runtime vertical slice `media.sources` | done | ✓ |
| **3** DI + REST API projection | done | ✓ |
| **4a** Lab HTML preview for `media.sources` | done | ✓ |
| **4b** Broader fake providers / next screens | open | |
| **4c** Debug tab draft (STATE + EVENTS poll) | done | ✓ |
| **5–8** Full SPA / live BCL / WS / replay | later | |

## 3. Phase-2 Entscheidungen

| Thema | Entscheidung |
|-------|--------------|
| Aggregat-Name | **`HuRuntimeState`** (nicht HuSnapshot) |
| Randverhalten Liste | **Clamp** (kein Wrap) — BMW UNKNOWN |
| Active vs Selected | `MediaState.ActiveSourceId` ≠ `NavigationState.SelectedItemId` |
| Diagnostics | `DiagnosticEvent` + `DiagnosticEventCollector` (in-memory, lock) |
| Evidence FIELD | `EvidenceStatus.Field` additiv |
| DI | `AddHuRuntime()` — lab **Singleton** (one HU per process); distinct from `HuStateMachine` |

## 4. Phase-3 API

| Method | Path | Verhalten |
|--------|------|-----------|
| GET | `/api/state` | `HuRuntimeState` JSON |
| GET | `/api/screens/current` | `ScreenModel` or 404 if no projector |
| POST | `/api/commands` | `{ "action": "RotateClockwise" }` → Apply + state/screen |
| GET | `/api/diagnostics` | In-memory `DiagnosticEvent[]` |

## 5. Testabdeckung

- `tests/iDriveSim.Core.Tests/HuRuntimeMediaSourcesTests.cs`
- `tests/iDriveSim.Web.Tests/HuRuntimeApiTests.cs`
- BCL/Transport/Integration unverändert grün

## 6. Bewusste Nicht-Implementierungen (bis Phase 3)

- SPA / WebUI / WebSocket
- BCL/Transport-Änderungen
- Detailplayer, Option, LongPress, volle Home-Tiles
- JSONL / Replay controls
- Multi-session HuRuntime

## 7. Vorschlag Phase 4 / 5

1. Nächster FIELD-Screen (z. B. Geräte-Liste oder Mitteilungen-Kachel) + Fake-Provider
2. Oder: kleines SPA nur für `media.sources` gegen die bestehende API
3. WS `/ws/state` erst wenn Polling für Debug unzureichend ist

## 8. Dokumente

| Datei | Rolle |
|-------|--------|
| `docs/ui-state-model.md` | Runtime-Modelle |
| `docs/diagnostics-model.md` | DiagnosticEvent + Sink |
| `docs/implementation-plan.md` | dieser Plan |
| `docs/ui-navigation.md` | Navigation + Clamp |
