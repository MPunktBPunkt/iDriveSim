# UI Debug / Diagnostics Concept

**Status:** Concept + first lab draft (2026-11-20).  
**Draft:** `wwwroot/` tabs HU | Debug — STATE from `/api/state`, EVENTS from `/api/diagnostics` (1.5 s poll). TRANSPORT/SESSION placeholders. Pause/Clear view only affect the UI buffer.  
**Date:** 2026-11-19 (draft updated 2026-11-20)

## 1. Rolle

Der Debug-Bereich ist eine **Beobachtungsschicht** über dem HU-Core — nicht die HU selbst und nicht ein Frontend-Log-Viewer.

```
HU Core Runtime Events
        ↓
Diagnostics Projection
        ↓
DiagnosticEvent / StateTransition / TransportSnapshot
        ├── Debug WebUI (WS)
        ├── events.jsonl
        ├── Tests
        ├── Replay (später)
        └── Session Export (später)
```

## 2. Struktur

```
DEBUG
├── STATE
├── EVENTS
├── TRANSPORT
└── SESSION

Optional später:
├── SIMULATION
└── REPLAY
```

State Machine kann unter STATE als Unteransicht oder eigener Tab liegen; konzeptionell Teil von STATE + Transition-Historie.

## 3. STATE

Anzeigen:

| Feld | Herkunft (Ist → Soll) |
|------|------------------------|
| Aktueller HU-/Session-State | `HuStateMachine.Current` → später Aggregate |
| Vorheriger State | Transition History |
| Current Screen-ID | NavigationState (NEEDED) |
| Selection | NavigationState (NEEDED) |
| Bluetooth | ConnectionState / Session peer |
| Session-ID | `ActiveSessionId` / SimulatorSession |
| BCL | BclSessionState + Evidence IMPLEMENTED |
| Etch | Stub status + Evidence STUB/PARTIAL |
| RHMI | Stub only → nicht als IMPLEMENTED |
| Letzte Aktivität / Uptime | RuntimeState (NEEDED) |

Beispielanzeige:

```
HU State: BclReady
Current Screen: media.sources
Selection: FM

Bluetooth: connected
Peer: OnePlus 12
BCL: ready          [IMPLEMENTED]
Etch: active/stub   [STUB]
RHMI: unknown/stub  [STUB / NOT_IMPLEMENTED UI]
```

## 4. STATE MACHINE

Bestehende Graph-Idee in `HuStateMachine` (Boot/Idle/BT/Session/BclReady/…):

```
BOOT → IDLE → BLUETOOTH_CONNECTED → SESSION_NEGOTIATING → BCL_READY
                                                      ├── ETCH (stub)
                                                      └── RHMI (stub / unknown)
```

Anzeigen je Transition:

- From / To
- Timestamp
- Trigger
- Reason
- Session-ID
- Evidence (classification, source, confidence)
- ImplementationStatus
- Error (falls invalid transition — bereits in `HuStateTransition.Error`)

## 5. EVENTS

Jedes Debug-Event (nach Projection):

```
DiagnosticEvent
├── id
├── timestamp
├── eventType
├── source
├── sessionId
├── stateBefore / stateAfter
├── payloadSummary          # keine Roh-Megabytes standardmäßig
├── severity
├── evidence
└── implementationStatus
```

Beispiele:

```
14:52:03.124  BCL RX     OPEN 4004
14:52:03.128  STATE      SessionNegotiating → BclReady
14:52:03.132  ETCH TX    capabilities
14:52:03.145  WATCHDOG   keepalive received
```

Bestehende Bausteine: `DomainEvent`, `TraceEvent` (`Core/Logging`), `HuStateTransition`, `InMemoryTraceSink` — **kein** `DiagnosticEvent`-Typ bisher.

## 6. TRANSPORT / PROTOCOL

| Anzeige | Ist |
|---------|-----|
| RFCOMM Status / Peer / Channel | BlueZ bridge: ch 6, TCP 38306 (docs) |
| Verbindungszeit / Reconnects | NEEDED (teilweise Session) |
| BCL RX/TX counts | NEEDED (Runner/Handler counters) |
| Etch RX/TX | Stub counters möglich |
| RHMI RX/TX | nur soweit Etch-Calls |
| Frame-Längen / Timing / Errors | Trace/Replay path |
| Last exchange | NEEDED |

## 7. SESSION

| Feld | Ist |
|------|-----|
| Session-ID, Peer, Transport | `SimulatorSession` |
| Verbindungszeit / last activity | erweitern |
| BCL / Etch / RHMI | project + Evidence |
| Watchdog | WD echo implemented in Bcl |
| Fehler / Reconnect-Historie | Partial (errors list) |

## 8. Controls (nur spezifiziert)

| Control | Zweck | Phase |
|---------|-------|-------|
| Pause Live View | WS-UI pausieren, Core läuft weiter | 6 |
| Clear Event View | UI-Buffer leeren | 6 |
| Export Session | JSONL / Bundle | 8 |
| Reset HU | `ResetRequested` / state reset | 6–7 |
| Disconnect Session | `DisconnectRequested` | 6–7 |
| Replay Session | ReplayTransport + clock | 8 |
| Scenario auswählen | CLI scenarios → Web | 8 |

**Nicht** ungefragt in diesem Analyse-Schritt implementieren.

## 9. Trennung Runtime Event vs DiagnosticEvent

Nicht jedes interne Detail wird öffentlich:

```
Runtime Event (DomainEvent / internal)
        ↓
Diagnostics Projection (filter, redact, summarize)
        ↓
DiagnosticEvent
```

Sensitive/große Payloads nur über explizite Detailansicht (später).

## 10. Evidence-Regel

Ein UI-Widget, das „RHMI: active“ zeigt, macht RHMI nicht zu FACT/IMPLEMENTED.  
Status kommt aus `EvidenceMetadata` / Feature Registry — Registry heute: Rhmi=`NotImplemented` trotz Etch-Stub (Inkonsistenz dokumentiert in `protocol-boundaries.md`).
