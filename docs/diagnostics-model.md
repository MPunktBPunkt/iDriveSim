# Diagnostics Model

**Status:** Target model. Docs-only step — no new types added.  
**Date:** 2026-11-19

## 1. Zweck

Ein zentraler Diagnostics-/Event-Stream aus dem HU-Core versorgt:

- Debug WebUI (WebSocket)
- `events.jsonl` Logging
- Tests
- Replay
- Session Export

Frontend-`console.log` ist **kein** Diagnostics-Kanal.

## 2. Bestehende Bausteine

| Baustein | Pfad | Lücke |
|----------|------|-------|
| `DomainEvent` | `Core/Events/DomainEvent.cs` | Runtime/UI events; keine Severity/Evidence-Pflicht |
| `HuStateTransition` | `Core/State/HuStateTransition.cs` | Gute Transition-Basis |
| `TraceEvent` | `Core/Logging/TraceEvent.cs` | Direction + hex + Evidence |
| `InMemoryTraceSink` | `Hosting/Tracing/` | In-process sink |
| `DoctorFinding` / `DoctorReport` | `Core/Diagnostics/` | Host readiness, nicht Session-Live |
| `EvidenceMetadata` | `Core/Evidence/` | Wiederverwenden |

**Fehlt:** `DiagnosticEvent`, Projection-Layer, JSONL-Writer, WebSocket fan-out.

## 3. DiagnosticEvent (Ziel)

```json
{
  "id": "evt-…",
  "eventType": "state-transition",
  "timestamp": "2026-11-19T14:52:03.128Z",
  "source": "bcl",
  "sessionId": "S-20261119-145203",
  "stateBefore": "SessionNegotiating",
  "stateAfter": "BclReady",
  "trigger": "BCL_CAPABILITIES",
  "reason": "BCL session authenticated",
  "payloadSummary": "HANDSHAKE ok; Active",
  "severity": "info",
  "evidence": {
    "classification": "FIELD",
    "source": "BCL session trace",
    "confidence": 0.95,
    "reference": "docs/… or fixture id",
    "observedAt": "2026-11-19T14:52:03.128Z",
    "notes": null
  },
  "implementationStatus": "IMPLEMENTED"
}
```

Hinweis: Beispiel-Trigger `BCL_CAPABILITIES` im Gesamtprompt ist illustrativ; im aktuellen Code signalisiert `BclSessionReady` den Übergang nach erfolgreichem Handshake/Active — Exact-Trigger-Namen bei Implementierung an `BclSessionRunner`/`HuStateMachine` angleichen.

## 4. StateTransition

Align mit bestehendem Record + Evidence-Erweiterung:

```
Timestamp, From, To, Trigger, SessionId, Source, EvidenceContext, Error
+ EvidenceMetadata?
+ ImplementationStatus?
```

## 5. Evidence

### Klassifikation (Docs + Ziel-Enum)

| Docs | Code heute |
|------|------------|
| FACT | `Fact` |
| MEASURED | `Measured` |
| FIELD | **fehlt** — ergänzen empfohlen |
| INFERENCE | `Inference` |
| HYPOTHESIS | `Hypothesis` |
| UNKNOWN | `Unknown` |

Zusatzfelder (bereits weitgehend in `EvidenceMetadata`): Source, Confidence, ObservedAt, Notes; Reference optional ergänzen.

### ImplementationStatus

| Docs-Prompt | Code heute |
|-------------|------------|
| IMPLEMENTED | `Implemented` |
| PARTIAL | `Partial` |
| PLANNED | — (nahe: nutzen oder map) |
| SIMULATED | — / `Stub` / `TestOnly` |
| UNKNOWN | — |
| NOT_IMPLEMENTED | `NotImplemented` |
| — | `Stub`, `ReplayOnly`, `TestOnly` |

**Empfehlung:** Bestehende Code-Enums erweitern statt paralleler String-Vokabeln. Docs behalten klare Labels; Mapping-Tabelle in API-Serialisierung.

## 6. Evidence gilt für Protokollzustände

| Zustand | Evidence | Implementation |
|---------|----------|----------------|
| BclReady nach Handshake | MEASURED/FIELD (Tests + Lab) | Implemented |
| Watchdog echo | MEASURED | Implemented |
| DEADBEEF knock silent | MEASURED | Implemented |
| Etch SAS challenge/login | MEASURED lab stub | Stub |
| RHMI getCapabilities void | MEASURED stub replies | Stub — **nicht** UI-IMPLEMENTED |
| Home-Tile Navigation | FIELD (Fotos) | NotImplemented (UI) |
| LongPress | UNKNOWN | NotImplemented |

Die Simulator-UI darf durch ihre Existenz keine unbelegte Funktion zu FACT/IMPLEMENTED machen.

## 7. Projection

```
Runtime Event
     ↓
Diagnostics Projection
  - filter noise
  - redact secrets
  - payload → payloadSummary
  - attach Evidence / ImplementationStatus
     ↓
DiagnosticEvent → consumers
```

## 8. JSONL / Replay-Grundlage

Später (Phase 8):

- Eine Zeile = ein DiagnosticEvent (oder kompakter Trace)
- Session-Export bundelt JSONL + Session metadata + optional hex fixtures
- `ReplayTransport` existiert bereits für Byte-Scripts — Event-Replay ist eine zusätzliche Schicht über Diagnostics, nicht Ersatz für Wire-Replay

## 9. API-Skizze (Konzept, nicht implementiert)

| Endpoint | Zweck |
|----------|-------|
| `GET /api/state` | HuRuntimeState / Snapshot |
| `GET /api/screens/current` | ScreenModel |
| `POST /api/commands` | ControllerAction / Reset / Disconnect |
| `WS /ws/state` | Snapshot-Updates |
| `WS /ws/diagnostics` | DiagnosticEvent stream |
| Existing `GET /health`, `GET /doctor` | beibehalten |

Konkrete Pfade bei Implementierungsfreigabe finalisieren.
