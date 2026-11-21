# B3 Golden Trace → RHMI Behavioral Simulation

```yaml
status: LANDED 2026-11-21
cycle: B3 GOLDEN TRACE → RHMI BEHAVIORAL SIMULATION
evidence: FIELD_B3_GATEB_20261121T112446Z (bt-analyzer)
fixture: fixtures/b3_gateb_20261121/
```

## Shift

Reverse Engineering of the NBT Evo Bluetooth control plane is **CLOSED** for
Transport / BCL / Etch / SAS / RHMI / AM / CDS / AV / Music DESCRIPTION.

iDriveSim’s job is now:

```
FIELD OBSERVATION
        │
        ▼
Golden Trace
        │
        ├── TRACE REPLAY   (counters / semantic events)
        ├── STATE REPLAY   (MusicState / RHMIState / AM catalog)
        └── BEHAVIORAL SIM (state + input → expected RHMI outputs)
                  │
                  ▼
             Field PoC (own RHMI client)
```

**Observed ≠ Required.** Log replay and behavioural model stay separate.

## Modes (`SimulatorMode`)

| Mode | Purpose |
|------|---------|
| `LabStub` | Legacy AcceptAny + void acks; `checkResource`→false unless cache seeded |
| `TraceReplay` | Regression against B3 method counts / semantic JSONL |
| `StateReplay` | Fold semantic events → `RhmiMusicState` / AM / resources |
| `BehavioralSim` | NP spine 444–447; emit events 660/661; action path 336/248 |

## Minimal Music spine (Handle 23)

| ID | Role |
|---:|------|
| 444 | source (`Spotify`) |
| 445 | artist |
| 446 / 447 | title |
| 660 | `multimediaInfo` |
| 661 | `statusbar` |
| 336 / 248 | actions |

Spotify ≠ `am_registerApp`. Media UI = `me.hufman.androidautoidrive.music` with
`active media source = Spotify`.

## Resource lifecycle

```
UNKNOWN → checkResource → true (cache hit) | false → setResource → available
                              ↓
                         initialize
```

B3 Field: **11× true, 0× setResource**. DESCRIPTION MD5
`e9e31c31110680e13b7a112a7d77eb55` (92 085 B).

## Code map

| Piece | Location |
|-------|----------|
| Fixture | `fixtures/b3_gateb_20261121/` |
| Loader | `B3GoldenFixture` |
| Semantic JSONL | `RhmiSemanticTrace` |
| Music state | `RhmiMusicState` / `RhmiBehavioralSimulator` |
| setData decode | `RhmiSetDataDecoder` |
| Resource cache | `RhmiResourceCache` |
| Stub wiring | `EtchSasStub` (`Mode`, `Behavioral`) |
| Tests | `B3GoldenTraceTests` |

## Next (not in this land)

1. Import Field `_result_rhmi_getCapabilities` (~5306 B) to stop lab re-login storm  
2. Minimal own RHMI client against BehaviouralSim  
3. One F20 Field PoC (`setData` 445/446 = PiDrive/Test)  
4. Optional standalone SAS signer  

Out of scope: further BT Classic / BCL / SAS crypto research.
