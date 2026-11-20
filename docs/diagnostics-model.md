# Diagnostics Model

**Status:** Phase 2 — `DiagnosticEvent` + in-memory collector implemented  
**Date:** 2026-11-19 (updated)

## 1. Zweck

Ein zentraler Diagnostics-/Event-Stream aus dem HU-Core versorgt später:

- Debug WebUI (WebSocket)
- `events.jsonl` Logging
- Tests
- Replay
- Session Export

Frontend-`console.log` ist **kein** Diagnostics-Kanal.

## 2. Implementiert (Phase 2)

| Typ | Pfad |
|-----|------|
| `DiagnosticEvent` | `Core/Diagnostics/DiagnosticEvent.cs` |
| `DiagnosticSeverity` | `Core/Diagnostics/DiagnosticSeverity.cs` |
| `IDiagnosticEventSink` | `Core/Diagnostics/IDiagnosticEventSink.cs` |
| `DiagnosticEventCollector` | `Core/Diagnostics/DiagnosticEventCollector.cs` |

`HuRuntime` publiziert u. a.:

- `controller-action`
- `selection-changed` (StateBefore/After = item ids)
- `selection-unchanged` (Clamp)
- `item-activated` (Press — Detail UNKNOWN / NotImplemented)
- `navigation-transition` (Back/Menu/Media)

**Lab UI:** Debug-Tab pollt `/api/diagnostics` (siehe `wwwroot/debug.js`).

**CLI JSONL:** `listen --log-dir DIR` → `SessionEventLog` (`sas/bcl/etch/session/transport.jsonl`) — eigener Kanal, noch nicht in die Web-Debug-UI verdrahtet.

**Noch nicht:** WebSocket, UI Export/Replay, Projection von BCL `DomainEvent`/`TraceEvent` → `DiagnosticEvent`.

## 3. DiagnosticEvent-Felder

Record: `Id`, `Timestamp`, `EventType`, `Source`, `Severity`, optional `SessionId`, `StateBefore`, `StateAfter`, `Trigger`, `Reason`, `PayloadSummary`, `Evidence`, `ImplementationStatus`.

Wiederverwendet: `EvidenceMetadata`, `ImplementationStatus` aus `Core/Evidence`.

## 4. EvidenceStatus.Field

Additiv ergänzt in `EvidenceStatus` + `EvidenceMetadata.Field(...)`.  
Foto-backed Fake-Quellen und der `media.sources`-Projector nutzen `Field` mit Source `Pictures/media-radio-quellen-fm-pidrive.jpg`.

## 5. Sink-Semantik

`DiagnosticEventCollector` ist **thread-sicher** (lock), speichert Events in Reihenfolge, `Snapshot()` / `Clear()` / `NextId()` für Tests.

Kein paralleler zweiter Bus angelegt; `DoctorReport` bleibt Host-Readiness; `TraceEvent` bleibt Wire-Trace.

## 6. Trennung Runtime vs Diagnostics

```
ControllerAction / State mutation (HuRuntime)
        ↓
IDiagnosticEventSink.Publish(DiagnosticEvent)
        ↓
Collector (tests) → later WS / JSONL
```

Phase 3+ kann BCL/`DomainEvent` über eine Projection in denselben Sink speisen — ohne Frontend-Logs.
