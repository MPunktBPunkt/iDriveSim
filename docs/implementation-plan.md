# Implementation Plan — UI / Runtime / Diagnostics

**Status:** Phase 2 vertical slice complete (2026-11-19)  
**Phase 1:** Architecture docs. **Phase 2:** `HuRuntime` + `media.sources` projection + diagnostics (no WebUI/API).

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
├── Minimal Web API (/health, /doctor)                 ✓ scaffold
└── Pictures/ HU reference photos                      ✓
```

### NEEDED (Phase 3+)

```
NEEDED
├── Wire HuRuntime to Hosting/DI / session lifecycle   ?
├── More fake providers (BT/Vehicle/Messages)          ?
├── REST: /api/state, /api/screens, /api/commands      ?
├── WebSocket / SSE live updates                       ?
├── HU WebUI + Debug WebUI                             ?
├── Sync ExperimentalFeatureRegistry vs Etch stub      ?
├── JSONL / Replay / Export                            ?
└── BCL DomainEvent → DiagnosticEvent projection       ?
```

## 2. Phasen

| Phase | Inhalt | Status |
|-------|--------|--------|
| **1** Analysis + docs | done | ✓ |
| **2** Domain/runtime vertical slice `media.sources` | done | ✓ |
| **3** Runtime integration + first API projection | **next (Freigabe)** | |
| **4** Broader fake providers | later | |
| **5–8** HU UI, Debug UI, live BCL, replay | later | |

## 3. Phase-2 Entscheidungen

| Thema | Entscheidung |
|-------|--------------|
| Aggregat-Name | **`HuRuntimeState`** (nicht HuSnapshot) |
| Randverhalten Liste | **Clamp** (kein Wrap) — BMW UNKNOWN |
| Active vs Selected | `MediaState.ActiveSourceId` ≠ `NavigationState.SelectedItemId` |
| Diagnostics | `DiagnosticEvent` + `DiagnosticEventCollector` (in-memory, lock) |
| Evidence FIELD | `EvidenceStatus.Field` additiv |
| DI | `HuRuntime` **nicht** in `ServiceCollectionExtensions` (Phase 3) |

## 4. Testabdeckung Phase 2

- `tests/iDriveSim.Core.Tests/HuRuntimeMediaSourcesTests.cs`
- Bestehende BCL/Transport/Integration-Tests unverändert grün

## 5. Bewusste Nicht-Implementierungen (Phase 2)

- SPA / WebUI / WebSocket / REST state API
- BCL/Transport-Änderungen
- Detailplayer, Option, LongPress, volle Home-Tiles
- JSONL / Replay controls

## 6. Vorschlag Phase 3 (nach Freigabe)

1. `HuRuntime` (+ Collector) in Hosting DI (scoped/per-session, nicht Singleton-Konflikt mit `HuStateMachine`)
2. Optional: `GET /api/state` + `GET /api/screens/current` (noch kein WS)
3. `POST /api/commands` → `ControllerAction`
4. Fake BT/Messages stubs nur soweit für nächsten Screen nötig
5. Weiterhin kein SPA, bis API stabil

## 7. Dokumente

| Datei | Rolle |
|-------|--------|
| `docs/ui-state-model.md` | Phase-2 Modellentscheidungen |
| `docs/diagnostics-model.md` | DiagnosticEvent + Sink |
| `docs/implementation-plan.md` | dieser Plan |
| `docs/ui-navigation.md` | Konzept (Clamp in ui-state-model konkretisiert) |
