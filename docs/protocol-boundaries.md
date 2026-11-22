# Protocol Boundaries — Reuse & Protection

**Status:** Baseline for UI/Runtime work  
**Date:** 2026-11-19  
**Rule:** Validated protocol code is not ported, rewritten in Rust, or casually refactored for UI convenience.

## 1. Ist-Architektur (kurz)

```
CLI / Web(scaffold)
        ↓
iDriveSim.Hosting  (BclSessionRunner, Scenarios, DI, Doctor)
        ↓
┌───────────────┬──────────────────┬─────────────────────┐
│ iDriveSim.Bcl │ Transport.*      │ iDriveSim.Core      │
│ framer/HS/WD  │ Abstractions      │ HuStateMachine      │
│ EtchSasStub   │ InMemory/Replay  │ DomainEvent         │
│               │ BlueZ bridge     │ Session/Evidence    │
└───────────────┴──────────────────┴─────────────────────┘
```

.NET 8, central package management, Serilog available, System.CommandLine CLI.

## 2. Wiederzuverwenden (nicht portieren)

| Komponente | Pfad | Status | Tests |
|------------|------|--------|-------|
| `BclEncoder` / `BclDecoder` / `BclFrame` | `src/iDriveSim.Bcl/` | Implemented | `BclFramerTests` |
| `BclHandshake` / F20 fingerprint | Bcl | Implemented | Framer + scenarios |
| `BclSessionHandler` | Bcl | Implemented | Unit + Integration |
| `BclSessionRunner` | Hosting | Implemented | `BclSessionRunnerTests` |
| `ITransportConnection` | Transport.Abstractions | Implemented | InMemory/Replay tests |
| InMemory / Replay / BlueZ transports | Transport.* | Implemented / bridge | Transport + Integration |
| `BlueZHostBridgeController` + scripts | BlueZ + `scripts/` | Implemented (host) | Probe smoke |
| `EtchSasStub` + codec/hashes | `Bcl/Etch/` | Lab Stub + Behavioral hooks | `EtchSasStubTests` |
| `RhmiBehavioralSimulator` / B3 fixture | `Bcl/Etch/` + `fixtures/b3_gateb_20261121/` | Partial (NP spine) | `B3GoldenTraceTests` |
| `SasPad` / `SasVerify` / `SasAuthState` | `Bcl/Etch/` | Observe/Verify (Strict optional) | `SasPadTests` / `SasVerifyTests` / `SasAuthStateTests` |
| `HuStateMachine` + DomainEvents | Core | Experimental UI/session FSM | `HuStateMachineTests` |
| Evidence vocabulary | Core/Evidence | Implemented | used by features |
| CLI doctor/scenario/listen/bluez | Cli | Implemented | manual + CI |

## 3. Geschützte Semantik (Breaking = Fail)

Änderungen an diesen Punkten brauchen explizite Freigabe und Test-Updates:

1. INIT magic `0x12 0x34 0x56 0x78`
2. F20 handshake: version 5, instanceId 14, buffer `0x4000`
3. DEADBEEF knock: zählen/loggen, **nie** Handshake auslösen
4. Watchdog dest `5001`: DATA echo mit Port-Swap
5. Etch dest `4004`: OPEN silent (DATAACK); reply ports `(phone_src, 4004)`
6. Wire-exact SAS challenge/login byte lengths/fixtures
7. `ITransportConnection` Read/Write contract
8. BlueZ host bridge ports (RFCOMM ch 6, TCP 38306/38307) ohne Doc-Update

## 4. Layer-Grenzen zur geplanten HU Runtime

| Layer | Darf UI/Runtime | Darf nicht |
|-------|-----------------|------------|
| Adapters (BT/Media/…) | State in Runtime publizieren | BCL-Frames bauen |
| HU Runtime | Navigation, ScreenModel, Commands | Handshake-Bytes ändern |
| BclSessionHandler | Von Runner owned | Von Web-Request-Threads concurrent ingest |
| WebUI | Commands + render models | Eigene „BCL ready“-Wahrheit |
| Debug UI | DiagnosticEvent konsumieren | console.log als Source of Truth |

**Ownership:** Eine Session = ein `BclSessionRunner` (oder äquivalenter Owner) serialisiert Ingest. UI steuert über Commands/Events, nicht durch paralleles Schreiben auf denselben Handler.

## 5. BCL / Etch / RHMI — ehrlicher Status

| Layer | Code-Realität | Feature Registry | UI-Darstellung |
|-------|---------------|------------------|----------------|
| BCL session | Implemented, tested | (implizit) | IMPLEMENTED |
| Mux/OPEN | Partial tracking | Partial | PARTIAL |
| Etch/SAS | Lab stub + optional SasPad/Verify | Partial, Enabled=false | PARTIAL |
| RHMI wire acks + Music NP spine | Partial via EtchSasStub + BehavioralSim | Partial | PARTIAL (Handle 23 spine) |
| AV control (`av_create`…`playerStateChanged`) | Stateful behavioural stub + semantic golden | Partial | PARTIAL (PLAY control-plane; see contract) |
| Audio transport (A2DP / other) | Explicit `AUDIO_TRANSPORT_UNKNOWN` | — | **UNKNOWN — dual-plane log still required** |
| AM/CDS | Stub replies / VIN event + B3 AM catalog | — | STUB / PARTIAL |
| RHMI screen graph / full resources | Absent (cache model only) | Partial | PARTIAL / UNKNOWN |
| AOA / USB MSC | Absent | NotImplemented | NOT_IMPLEMENTED |

**Field reminder (2026-11-22):** Etch `PLAY` ≠ audible audio. See bt-analyzer PLAY boundary skim; do not teach the UI that `playing=true` implies a proven audio path.

## 6. Risiken eines UI-/Runtime-Umbaus

1. Singleton `HuStateMachine` in DI vs. multi-session Web
2. Langlebige UI-Session vs. `StopWhenActive` Runner-Optionen in Tests
3. Vermischung von UI-Navigation mit Session-FSM-Enum
4. Refactor „für saubere Models“ in Bcl/Etch ohne Not
5. Port-Konflikt HTTP 38304 vs. Bridge 38306/38307
6. Feature-Registry lügt relativ zum Etch-Stub → Debug zeigt falschen ImplementationStatus

## 7. Vorhandene Web-/API-Grenze

`src/iDriveSim.Web/Program.cs`:

- `GET /` deferred text
- `GET /health`
- `GET /doctor`
- `EnableWebUi = false`
- Kein WebSocket, kein `/api/state`, kein SPA

Neue API soll Hosting/Core erweitern, Protokollprojekte möglichst nur **lesen**/Events abonnieren.

## 8. Was nicht vorgeschlagen wird

- Kein Wechsel zu Rust
- Keine Microservice-/Cloud-Zerlegung
- Keine neue Datenbank für MVP-State
- Kein Container-Zwang (deploy/docker existiert optional; Runtime bleibt LXC/host-bridge)
- Kein Rewrite von BclSessionHandler „in die WebUI“
