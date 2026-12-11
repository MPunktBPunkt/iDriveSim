# B3 Golden Trace → RHMI Behavioral Simulation

```yaml
status: LAB CLOSED 2026-11-21 (Dual-ESP PASS d4c1281)
cycle: B3 GOLDEN TRACE → RHMI BEHAVIORAL SIMULATION → F20 SUFFICIENCY
evidence: FIELD_B3_GATEB_20261121T112446Z (bt-analyzer)
lab_pass: LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133709Z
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
| `BehavioralSim` | NP spine 444–447; emit events 660/661; **separate** action paths 336 (Music Entry→AV) / 248 (playlist→660); AV→PLAY→`AUDIO_UNKNOWN` |

## Minimal Music spine (Handle 23)

| ID | Role |
|---:|------|
| 444 | source (`Spotify`) |
| 445 | artist |
| 446 / 447 | title |
| 660 | `multimediaInfo` |
| 661 | `statusbar` |
| 336 | Music Entry → AV setup (wire FACT; name INFERENCE) |
| 248 | Apps/Toolbar → 660 playlist path (do not merge with 336) |
| 456 / 458 / 655 | cover / playlist / statusbar (optional NP fields) |

E2E contract (AUTH→…→`AUDIO_TRANSPORT_UNKNOWN`):
[`F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md`](F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md).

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

### LAB FACT — 92 KB upload timeout (simulator lifecycle)

Dual-ESP first attempt (`133537Z`) failed when the lab path tried
`setResource` of the full 92 KB DESCRIPTION → **RFCOMM timeout**.
Cache-Hit + Digest-Seed (`133709Z`) → **PASS**.

This is **LAB FACT / Simulator-Lifecycle-Evidence**, not proof of F20 internal
cause. It aligns with B3 (cache hit, no upload) and is why iDriveSim defaults to
seeded digests in Behavioral/Trace modes. Details:
[`lab-results-2026-11-21-music-np-spine.md`](lab-results-2026-11-21-music-np-spine.md).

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

## iDriveSim defaults (Dec 2026)

- **HU → phone `rhmi_onActionEvent`:** preview list/toolbar presses with wire `actionId` from the Music DESCRIPTION (248 / 336).
- **`IDRIVESIM_F20_MUSIC_SPINE`:** default on — seeds Handle-23 layout on `rhmi_setData`, void `av_requestConnection` → `av_connectionGranted`. Set `=0` for bare LabStub.

## Next

1. Dual-plane A2DP logging beside BCL (L2 / 17d) — keep `AUDIO_TRANSPORT_UNKNOWN` until Field proof  
2. **F20 sufficiency probe** — synthetic PiDrive strings on minimal spine  
   → [`F20-RHMI-SUFFICIENCY.md`](F20-RHMI-SUFFICIENCY.md)  
3. PiDrive own RHMI client (after Field answer)  
4. Optional standalone SAS signer  

**Frozen until F20 probe:** further BT Classic / BCL / Etch / SAS crypto research.
