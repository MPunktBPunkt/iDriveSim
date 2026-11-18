# iDriveSim

Evidence-driven experimental iDrive / BMW HU simulator (Linux/BlueZ MVP). **Not** a full NBT Evo emulator.

## Status

- Core HU state machine, BCL framer/session, in-memory + replay transports: working
- BlueZ RFCOMM/SDP: scaffold + `doctor` only (BlueZ userspace not installed here yet)
- Web UI: **deferred** (operator HU photos pending); planned HTTP port **38304**

## Quick start

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
dotnet build iDriveSim.sln -c Release
dotnet run --project src/iDriveSim.Cli -c Release -- doctor
dotnet run --project src/iDriveSim.Cli -c Release -- scenario bcl-handshake
dotnet test iDriveSim.sln -c Release
```

## Environment

Primary runtime today: Debian LXC `DebianCursor` at `192.168.178.187` (no dedicated Proxmox VM created — host API unavailable).

See `docs/` for inventory, protocol analysis, license decision, and UI/port notes.
