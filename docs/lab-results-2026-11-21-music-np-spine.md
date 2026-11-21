# Lab results — Music NP Spine Dual-ESP (2026-11-21)

```yaml
claim_level: LAB FACT (simulator lifecycle — not F20 behaviour)
upstream: bt-analyzer d4c1281
pass: LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133709Z
fail: LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133537Z
spine: 444–447 / 660·661 / 336·248 → MUSIC_NP_SPINE
```

## Verdict

**Minimal Music NP Spine = LAB CLOSED** (Dual-ESP on `.108`).

```
initialize → setData(444…447) → event 660/661 → action 336/248 → ACK
        → MUSIC_NP_SPINE → LAB PASS
```

| Metric | PASS run |
|--------|----------|
| hold | 63.25 s · `RUNTIME_ACTIVE` |
| setData models | 444 · 445 · 446 · 447 |
| events | 660 · 661 |
| actions | 336+248 TX/RX/ack |
| sink | `MUSIC_NP_SPINE` · `seq_phase=complete` |

Evidence (bt-analyzer):
`docs/evidence/LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133709Z/`

Host unit tests (bt-analyzer `55fff18`): 2/2 OK before Dual-ESP.

## LAB FACT — first failure (133537Z)

| Step | Result |
|------|--------|
| 92 KB `setResource` (Music DESCRIPTION) | RFCOMM timeout |
| hold | 6.04 s · no `RUNTIME_ACTIVE` |
| setData / events / actions | 0 |

**Fix that produced PASS:** Cache-Hit + Digest-Seed (no 92 KB upload).

This matches B3 Field Resource Lifecycle evidence:

| Context | checkResource | setResource |
|---------|---------------|-------------|
| B3 Field | 11× true | 0× |
| Lab fail | upload attempted | 92 KB → timeout |
| Lab pass | digest seeded / cache hit | 0× |

### Epistemic boundary

```
LAB FACT / Simulator-Lifecycle-Evidence
        ≠
F20-HU internal cause proof
```

The timeout proves the **lab/simulator path** cannot reliably push the full
DESCRIPTION over Dual-ESP RFCOMM in this setup. It does **not** prove the real
F20 rejects or times out the same upload for the same reason. It does show that
iDriveSim’s resource model (cache hit without forced `setResource`) is the
correct lab default — aligned with observed Field B3.

## How this lands in iDriveSim

| Piece | Role |
|-------|------|
| `RhmiResourceCache` + B3 MD5 seed | Lab/Behavioral cache-hit path |
| `fixtures/b3_gateb_20261121/expected/resource_checks.json` | Golden: 11× true, 0× setResource |
| `SimulatorMode.BehavioralSim` | NP spine state + events |
| Dual-ESP seq | Lives in bt-analyzer (`lab_music_np_spine_seq.py`); iDriveSim consumes the lifecycle lesson |

## Next — F20 sufficiency (OPEN)

See [`F20-RHMI-SUFFICIENCY.md`](F20-RHMI-SUFFICIENCY.md).

Bluetooth Classic / BCL / Etch / SAS research track: **FROZEN** until that one
Field probe answers the sufficiency question.
