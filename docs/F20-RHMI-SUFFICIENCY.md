# F20 RHMI Sufficiency Probe (next Field test)

```yaml
status: OPEN — next test
question: sufficiency (not transport)
bt_research: FROZEN until this probe
prerequisite: LAB_MUSIC_NP_SPINE Dual-ESP PASS (d4c1281)
```

## Question

> Reicht die aus der echten Music-RHMI-DEFINITION extrahierte Minimal-Spine
> **444–447 + 660/661 + 336/248** aus, um auf dem **realen F20** einen
> sichtbaren/interaktiven RHMI-Zustand zu erzeugen?

Das ist eine **Sufficiency Question**, kein Bluetooth-RE.

## Minimal Field chain

```
SAS
 ↓
RHMI
 ↓
Music-artige Session (Handle-23-ähnlich)
 ↓
initialize
 ↓
444 = source
445 = artist
446 = title
447 = title / secondary
 ↓
660 / 661
 ↓
336 / 248
 ↓
ACK
```

Nicht: komplette Music-App, Browse, Cover-Art, alle AM-Apps.

## Artificial values (mandatory)

Use unmistakably synthetic strings so HU display cannot be confused with
leftover Spotify/AAIdrive state:

| Model | Value |
|------:|-------|
| 444 | `PiDrive` |
| 445 | `PiDrive Test` |
| 446 | `RHMI Field Probe` |
| 447 | `RHMI Field Probe` |

## PASS criteria (at least)

1. SAS accepted  
2. RHMI session established  
3. Relevant models accepted (no fatal ServiceException storm)  
4. **Visible** UI state on F20  
5. Action **336 or 248** returns from HU  
6. Our ACK is processed correctly  

## Diagnostic if setData OK but no UI

Not a transport failure. Check missing prerequisites:

- App registration / app context  
- RHMI resource (DESCRIPTION known / cache)  
- Model↔widget binding sufficiency  
- Initialize state  
- Action/Event handler binding  

## Status ladder

| Layer | Status |
|-------|--------|
| Bluetooth Transport | CLOSED |
| BCL / Etch | CLOSED |
| SAS OEM | CLOSED |
| RHMI protocol | CLOSED |
| Music DESCRIPTION | CLOSED |
| Handle-23 correlation | largely CLOSED |
| Minimal Music NP Spine | **LAB CLOSED** |
| iDriveSim Replay/Behavior | **LAB CLOSED** |
| F20 own RHMI sufficiency | **OPEN — this test** |
| PiDrive own RHMI client | thereafter |

## Out of scope until PASS/FAIL recorded

- Further BT Classic / BCL / Etch / SAS crypto research  
- Full 643-ID UI port  
- TEXTDB / IMAGEDB completeness  
- Standalone signer as blocker  
