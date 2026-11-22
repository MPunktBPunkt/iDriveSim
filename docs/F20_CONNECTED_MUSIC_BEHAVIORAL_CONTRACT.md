# F20 Connected Music — Behavioral Contract (iDriveSim)

```yaml
status: v1 2026-11-22
source_forensic: bt-analyzer FIELD_B3_GATEB_20261121T112446Z
  /forensic/F20_CONNECTED_MUSIC_END_TO_END_TIMELINE.md
claim_model: FACT | INFERENCE | UNKNOWN
scope: HU lab behavioural specification — not a full NBT Evo emulator
```

Forensik (Timeline) sagt *was wann beobachtet wurde*.  
Dieses Dokument sagt *was der HU-Simulator aufgrund der Evidenz tun muss*.

## Primary chain (behaviour, not method list)

```
AUTHENTICATED
  ↓
RHMI_READY
  ↓
MUSIC_CREATED / MUSIC_INITIALIZED
  ↓
MUSIC_DATA_READY          (Handle 23 · models 444–447; 456/458/655 optional)
  ↓
MUSIC_ENTRY               (triggered by Action 336 — wire FACT; name INFERENCE)
  ↓
AV_CONNECTED              (create → requestConnection → connectionGranted)
  ↓
PLAY_REQUESTED            (av_playerStateChanged PLAY observed)
  ↓
AUDIO_TRANSPORT_UNKNOWN   (explicit terminal / holding state for v1)
```

Wire events remain a separate plane from state transitions and model updates.

## Phase contract

| Phase | Requires / triggered by | Notes |
|-------|-------------------------|--------|
| `AUTHENTICATED` | `sas_certificate`, `sas_login` | SAS FSM; reject → `AUTH_REJECTED` |
| `RHMI_READY` | caps + create + initialize (bootstrap) | Field caps default |
| `MUSIC_CREATED` | Handle 23 registered | `me.hufman.androidautoidrive.music` |
| `MUSIC_INITIALIZED` | `rhmi_initialize` on Handle 23 | |
| `MUSIC_DATA_READY` | models 444–447 (444 optional live) | Cover 456 / playlist 458 / status 655 optional |
| `MUSIC_ENTRY` | **Action 336** wire observed | Effect: `music_entry_path` + `av_setup_follows` — **not** `entryButton` |
| `AV_CONNECTED` | `av_create` → `requestConnection` → `connectionGranted` | Stateful stub |
| `PLAY_REQUESTED` | `av_playerStateChanged(PLAY)` observed | Control plane only |
| `AUDIO_TRANSPORT_UNKNOWN` | default after PLAY | Not `playing = audio` |
| `AUTH_REJECTED` | Strict/verify fail | Valid negative state |
| `AV_CONNECTION_DENIED` | grant denied path | Valid negative state |

## Action paths (do not merge)

```
336 ── Music Entry / NP path ──► AV setup ──► PLAY_REQUESTED ──► AUDIO_UNKNOWN
248 ── Apps/Toolbar path ──────► Event 660 ──► playlist-related state
```

XML names are **annotations only** (INFERENCE). Simulator FACT = wire + behavioural effect.

## AV control states

`AV_IDLE` → `AV_CREATED` → `AV_CONNECTION_REQUESTED` → `AV_CONNECTED`  
→ `AV_PLAY_REQUESTED` → `AV_PLAYING_UNKNOWN` | `AV_STOPPED` | `AV_CONNECTION_DENIED`

`AV_PLAYING_UNKNOWN` = control-plane PLAY observed; **audio_output stays UNKNOWN**.

## Audio boundary

```
PLAY (wire)
  → PLAY_REQUESTED
  → CONTROL_PLAY_CONFIRMED   (playerStateChanged observed)
  → AUDIO_TRANSPORT_UNKNOWN
       ├── AUDIO_TRANSPORT_OBSERVED      (future Field dual-plane)
       └── AUDIO_TRANSPORT_NOT_OBSERVED  (valid negative / lab state)
```

`playerStateChanged` is an **observed event**, not an audio engine.

## MusicState fields

| Model | Field | Claim |
|------:|-------|--------|
| 444 | provider / source | FACT when set |
| 445 | artist | FACT |
| 446 / 447 | title / secondary | FACT |
| 456 | cover present | FACT if observed; optional |
| 458 | playlist | FACT if observed; optional |
| 655 | statusbar text | FACT if observed; optional |
| — | audio | **UNKNOWN** until dual-plane proof |

Preview may show Spotify + artist + title + cover **without** claiming audible audio.

## Code map (v1)

| Piece | Location |
|-------|----------|
| Phases / AV / Audio enums | `MusicE2eStates.cs` |
| Session driver | `RhmiBehavioralSimulator` |
| Models | `MusicRhmiSpine`, `RhmiMusicState` |
| Semantic AV layer | `fixtures/…/semantic_trace.jsonl` (`layer: av` / `audio`) |
| Contract tests | `MusicE2eBehavioralTests` |

## Non-goals (v1)

- Invented A2DP / audible playback implementation
- Merging 336 and 248
- Treating Etch PLAY as proven audio
- Full RHMI screen graph / browse lists
