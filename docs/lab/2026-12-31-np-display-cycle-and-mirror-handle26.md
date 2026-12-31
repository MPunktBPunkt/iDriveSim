# Now-playing display cycle + screen-mirror handle 26 (31.12.2026)

**Evidence:** A-2026-199 (add-on **531** / handle **26**), F20 Spotify **451/452/462** (161554).

## S5 — Now-playing lab UX (Web HU preview)

Surrogate only — **not** measured BMW auto-layout timing.

| Feature | Control | Default |
|---------|---------|---------|
| Rotate on **Aktuelle Wiedergabe** / track stage cycles **Cover → Metadata → Progress** | `IDRIVESIM_NP_ROTATE_CYCLE=1` | on |
| Auto cycle every **5 s** on same screens | `IDRIVESIM_NP_AUTO_CYCLE=1`, `IDRIVESIM_NP_AUTO_CYCLE_SEC=5` | on / 5 |
| Playback clock when `duration` + wire/session NP | `IDRIVESIM_PLAYBACK_SIM=1` | on |

Wire from phone (**451/452/462/440**) still drives `RhmiMusicState`; sim can advance position between ticks when duration is known.

## S6 — Screen mirror Etch

| Item | Sim |
|------|-----|
| Handles **25** (B3) + **26** (F20) | `RhmiApplicationRegistry.SeedB3FieldHandles` |
| `setData` **531** IMAGEDATA | `ScreenMirrorRhmiSpine`, `RhmiBehavioralSimulator` |
| Status **512/513** strings | Layout preview (`Layouts.NoteModel`) |
| Inject without phone | `POST /api/lab/inject-frame?mirror=1` → handle **26**, model **531** |

## Verify

```bash
cd ~/projects/idrivesim
dotnet test tests/iDriveSim.Bcl.Tests -c Release --filter FullyQualifiedName~ScreenMirror
dotnet test tests/iDriveSim.Core.Tests -c Release --filter FullyQualifiedName~NowPlayingLab
```

```bash
curl -sS -X POST 'http://127.0.0.1:38304/api/lab/inject-frame?mirror=1' \
  --data-binary @fixtures/rhmi/apps/README.md  # replace with small JPEG in lab
```