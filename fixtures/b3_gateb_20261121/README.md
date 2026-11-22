# B3 Gate B — Golden Behavioral Fixture

```yaml
evidence_id: FIELD_B3_GATEB_20261121T112446Z
source: ../bt-analyzer/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/
claim: FIELD OBSERVED (not every message is required)
purpose: Golden Trace → Semantic State → RHMI Behavioral Model
```

## What this fixture is

Frozen **expected session behaviour** from the real F20 Field B3 capture
(2026-11-21). iDriveSim uses it for:

1. **TRACE REPLAY** — counters / method histogram regression  
2. **STATE REPLAY** — reconstruct Music / RHMI / AM state  
3. **BEHAVIORAL SIM** — Drive Music NP spine from internal state  

Raw BCL bins and btmon captures stay in **bt-analyzer** (too large / unsanitized
for this repo). This tree holds only the **semantic golden** layer.

**2026-11-22 PLAY boundary:** Field Etch PLAY is anchored at `P@0x000315a6`. Post-PLAY bulk on BCL dest 4004 is RHMI-fragment-shaped; **audio transport NOT PROVEN**. Lab NP spine without `av_*` is incomplete vs Field — see `expected/music_state.json` → `av_control_plane` and bt-analyzer `PLAY_BOUNDARY_SKIM_20261122.md`.

## Layout

```
expected/
  session.json          # method counts + Gate-B milestones
  music_state.json      # Now-Playing spine (444–447 …)
  rhmi_state.json       # Handle 23 + resource cache expectations
  am_apps.json          # five am_registerApp (Spotify ≠ AM)
  resource_checks.json  # 11× true, 0× setResource
rhmi/
  semantic_trace.jsonl  # curated setData / events / actions
  handle23_spine.json   # frozen minimal PoC IDs
  field_capabilities.json              # 176-flag Field map (listen default)
  field_rhmi_getCapabilities_result.bin # wire-exact 5306 B sample
  field_capabilities.meta.json
resources/
  music_description.json  # MD5/SHA-256 fingerprint (DESCRIPTION CLOSED)
```

## Epistemic rule

```
Observed ≠ Required
```

Log-replay and behavioral simulation stay separate. This fixture proves what the
HU *did* after SAS login — not every internal HU rule.

## Lab validation (Dual-ESP)

Minimal spine **LAB CLOSED** via bt-analyzer `d4c1281`
(`LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133709Z`). First fail proved 92 KB
`setResource` is a **simulator/lab RFCOMM lifecycle** hazard — document as LAB
FACT only; see `docs/lab-results-2026-11-21-music-np-spine.md`.

Next: F20 sufficiency (`docs/F20-RHMI-SUFFICIENCY.md`), not more BT RE.
