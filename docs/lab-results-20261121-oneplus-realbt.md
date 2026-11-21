# Lab results — OnePlus Real-BT Vollsession (2026-11-21)

```yaml
status: PARTIAL
host_bcl: PASS (brief)
aaidrive_ui: FAIL (not stable green)
lab_phone_tcp: PASS
```

## Goal

Mobile Geräte / Media Press → real connect (Variante 2): ACL + BCL/AAIdrive session,
peer moves above **Bekannte Geräte** only when actually connected.

## What landed (code)

- No fake OnePlus-as-connected when FM active (`FakeManageDevicesProvider`)
- `IDRIVESIM_REAL_BT=1` → `LabBtSessionCoordinator` in Web
- Lab peer map [`fixtures/lab_peers.json`](../fixtures/lab_peers.json)
- **BT-Analyzer-Phone** → `connectMode: tcp-fake` (bridge `:38307`)
- OnePlus → ACL path (phone→BMW preferred; HU→phone best-effort)

## Lab phone (PASS)

```text
bash scripts/smoke_rfcomm_bcl.sh   # PROFILE=etch SAS_VERIFY=observe
→ BclState=Active, Field caps n=176, cds VIN, smoke: OK

Web Press BT-Analyzer-Phone:
→ Lab fake phone :38307 → BCL Active → UI now-playing, peer connected
```

## OnePlus (PARTIAL / FAIL for AAIdrive green)

### Observed sequence

| Step | Result |
|------|--------|
| CSR `71:02` = BMW 38304, CoD `0x340408` | OK |
| Bridge on `71:02` ch6 | OK |
| Phone ACL `Connected: yes` | OK (MyBMW sees link) |
| SPP `spp_newconn` hci3 | OK (after delay / bounce) |
| BCL Active + ~70 KiB RX / ~59 KiB TX / 138 frames | OK (brief) |
| `am_reg` / `setData` | **0** |
| AAIdrive UI stable green | **FAIL** |
| Session end | `pipe_closed` → listen restarts; AAIdrive drops |

### Smoking guns

1. **ACL ≠ AAIdrive green** — MyBMW can show connected while AAIdrive waits for SPP/BCL.
2. **Knock-only flaps (56 B, `bytesOut=0`)** — Dummy does not HS on silent knock; phone must send INIT `12345678` for a fresh session. Seen when AAIdrive was stuck in reconnect mode.
3. **Wrong adapter / dual BMW** — SPP landed on CSR `hci3` while Bridge/BMW identity briefly on ESP; fixed by sole BMW on `71:02`.
4. **Computer CoD `0x4c0104`** — blocks AAIdrive RFCOMM; must pin `0x340408`.
5. **HU→phone `bluetoothctl connect`** — often fails / SSH-blocks; real path is **phone→BMW**. Coordinator soft-waits after HU ACL attempt.
6. **Session not held** — BCL reaches Active then RFCOMM pipe closes (~30 s in one bounce); UI Preview may still show “connected” from last success while phone ACL is already down.

### Epistemic

- Host **BCL Active** with Field B3 caps is **Measured**.
- Stable AAIdrive green + `am_reg>0` on this stub is **not yet Measured** (still open — NEXT §19).
- Lab TCP fake-phone Vollsession through Web is **Measured PASS**.

## Operator recipe (next OnePlus try)

```bash
export IDRIVESIM_REAL_BT=1
export BT_ADAPTER=00:1A:7D:DA:71:02
export IDRIVESIM_PEER_ONEPLUS=AC:C0:48:5E:CB:20
# sole BMW on CSR; CoD pin 0x340408; bridge deploy on BT_ADAPTER
dotnet run --project src/iDriveSim.Web -c Release --urls http://0.0.0.0:38304
# UI: Press OnePlus → wait “Verbindung über Bluetooth…”
# Phone: Force-stop MyBMW+AAIdrive → connect to BMW 38304 → open AAIdrive
# Expect log: ACL Connected → BCL Active; watch am_reg>0 and no pipe_closed
```

## Related

- [`NEXT_TESTS.md`](NEXT_TESTS.md) §19 / §19b  
- [`FIELD-CAPS.md`](FIELD-CAPS.md)  
- Lab phone smoke: `scripts/smoke_rfcomm_bcl.sh`
