# BlueZ host bridge

## Why

Unprivileged LXC (`DebianCursor` @ `192.168.178.187`) cannot open `AF_BLUETOOTH`
(`EAFNOSUPPORT` — Bluetooth is not netns-aware). Installing `bluez` inside the CT
does **not** yield a working `bluetoothd` management interface.

BlueZ runs on the Proxmox host:

| Item | Value |
|------|-------|
| Host | `192.168.178.108` (`root@` via existing SSH key) |
| Controllers | `BMW 38304` ×2 + `BT-Analyzer-Phone` |
| iDriveSim default adapter | `C8:C9:A3:CB:37:96` (second BMW 38304) |
| RFCOMM channel | `6` (F20 BCL, MEASURED) |
| TCP bridge port | `38306` (localhost on host; SSH `-L` from LXC) |

This matches the sibling pattern in `bt-analyzer/docs/HOST_BT.md`.

## Commands

```bash
dotnet run --project src/iDriveSim.Cli -c Release -- bluez deploy
dotnet run --project src/iDriveSim.Cli -c Release -- bluez status
dotnet run --project src/iDriveSim.Cli -c Release -- doctor
```

## Safety

- Do **not** take over `C0:B8:83:34:F4:62` (bt-analyzer phone adapter).
- Prefer the dedicated second `BMW 38304` adapter for iDriveSim.
- Bridge binds `127.0.0.1:38306` on the host only (no LAN exposure).
