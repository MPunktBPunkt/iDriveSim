# Lab — PiDrive `am_registerApp` + Music NP (2026-11-21)

```yaml
status: PASS
path: BT-Analyzer-Phone tcp-fake → :38307 → idrivesim Web BCL
profile: bt_host_fake_phone --profile pidrive
```

## Goal

First product step on Connected path (Pfad C): register **PiDrive** in the Media/Radio list and open a PiDrive Now-Playing / menu shell.

## Setup

| Role | Adapter / endpoint |
|------|--------------------|
| HU | ESP `7B:0A` = `BMW 38304`, CoD `0x340408` |
| Phone | `37:96` = BT-Analyzer-Phone (`tcp-fake`) |
| CSR | Lab-CSR8510 (idle) |
| Preview | `http://host:38304` (`IDRIVESIM_REAL_BT=1`) |

## Sequence (wire)

```
INIT → HS → SP4 → OPEN 5001/4004
→ sas_certificate / sas_login
→ rhmi_getCapabilities (Field B3 ~5306 B)
→ cds VIN
→ am_create (handle 10)
→ am_registerApp(name=PiDrive, package=me.pidrive.app, Multimedia)
→ rhmi_setData(23, 444..447)  # PiDrive / PiDrive Menu / Lab Test / RHMI Field Probe
→ hold 25 s WD
```

## Result

| Check | Result |
|-------|--------|
| BCL Active | PASS |
| `_result_am_registerApp` void | PASS |
| Media list contains `source.pidrive` / **PiDrive** | PASS (~12 s after Press) |
| setData 444–447 void | PASS |
| Now Playing `PiDrive` / `PiDrive Menu` / `RHMI Field Probe` | PASS |
| Press PiDrive → NP shell (not BT pairing) | PASS |

## Concept (next)

1. **AM** = list entry (`am_registerApp`)  
2. **RHMI Music template** (Handle-23 spine) = UI content — no custom XML (cert whitelist)  
3. Later: `am_addAppEventHandler` + browse models for a real submenu tree  
4. F20 sufficiency probe still OPEN ([`F20-RHMI-SUFFICIENCY.md`](F20-RHMI-SUFFICIENCY.md))

## Code

- `scripts/bt_host_fake_phone.py` — `--profile pidrive`
- `LabBtSessionCoordinator` — tcp-fake spawn uses pidrive
- `FakeMediaSourceProvider.FromConnectedApp` → stable `source.pidrive`
- Press PiDrive → `OpenNowPlaying` (excluded from BT pairing)
