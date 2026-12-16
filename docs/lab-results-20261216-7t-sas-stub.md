# Lab 2026-12-16 — OnePlus 7T, SAS-Stub-Deploy (teilweise)

**Host:** `192.168.178.187`, `idrivesim-web.service` Release-Neustart nach Merge (SAS `authorized_wire`, Auth-Gate, Re-Login, CDS-Ident-Sync).

## Code verifiziert (automatisch)

- `dotnet test tests/iDriveSim.Bcl.Tests` — 113 grün inkl. neuer `F20SasCertTests` (authorized_wire, auth-gate, re-login).

## Handy (WLAN-ADB `192.168.178.43:38547`)

| Schritt | Ergebnis |
|---------|----------|
| iDriveLab **0.3.46** | App läuft |
| `adb-tunnel-reverse.sh` + `CONNECT_TUNNEL` **4007** + `START_AUTH` | TCP-Sessions am Sim (**Journal:** `TcpEtchTunnelHostedService` connect auf **4004**), aber **caps=0, logins=0** — kein vollständiger SAS-Abschluss (Desk: myBMW-`signChallenge` für Tunnel-Pfad erforderlich wie am F20) |
| RFCOMM / BCL | **Nicht grün:** `idrivesim-rfcomm-bridge.service` auf `.108` bleibt in `start-pre` (Pin/btmgmt), `LabBtSessionCoordinator` loggt `bridge service not active` |
| `lab_agent_phone.sh rfcomm-probe` **00:1A:7D:DA:71:02 ch6** | **OK** (555 ms) — SPP zum CSR grundsätzlich erreichbar |
| AAIdrive **labdbg** Launcher | Gestartet, keine neue BCL-Session am Sim (Bridge down) |

## Session-Inbox

Keine neue `session-*` Upload von heute. Letzte Inbox: `~/idrive-lab/inbox/session-20261215-174135` (F20-Tunnel, nicht Sim).

## Nächster Operator-Schritt (voller iDriveLab-Sim-Lauf)

1. Bridge auf `.108` reparieren (`BT_ADAPTER=00:1A:7D:DA:71:02`, A2DP — siehe `docs/LAB-REAL-BT-ONEPLUS.md`).
2. iDriveLab: **RFCOMM** → BMW **38304** verbinden (kein ADB-Intent; UI „Verbinden“ oder Auto-Connect).
3. **Anmelden** (Sim: `IDRIVESIM_F20_SAS_CERT_POLICY=off`, Default).
4. Session **Senden** → Inbox prüfen auf `sas_login`, `rhmi_getCapabilities`, `cds.jsonl`.