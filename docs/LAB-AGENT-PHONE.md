# Lab Agent — Steuerung vom iDriveSim-Host (`.187`)

Die **Lab-Agent-APK** (`lab.mobile.agent`) läuft auf dem OnePlus und bietet HTTP auf **`127.0.0.1:18765`**.  
iDriveSim auf DebianCursor erreicht sie über **WLAN-ADB + Port-Forward** — dieselbe API nutzt **iDriveLab** direkt auf dem Telefon.

**Kanonische API:** [`mobile/android-lab/AGENT-APK.md`](../../mobile/android-lab/AGENT-APK.md)  
**Handy-ADB gesamt:** [`LAB-PHONE-ADB-CAPABILITIES.md`](LAB-PHONE-ADB-CAPABILITIES.md)  
**iDriveLab-Integration:** [`idrivelab/docs/LAB-AGENT-IDRIVELAB.md`](../../idrivelab/docs/LAB-AGENT-IDRIVELAB.md)

---

## Schnellstart (vor Real-BT / Preview)

```bash
# Einmalig
/home/martin/projects/mobile/android-lab/scripts/adb-agent-install.sh
# Bedienungshilfe am Handy für Lab Agent aktivieren

# Vom iDriveSim-Repo
chmod +x scripts/lab_agent_phone.sh
./scripts/lab_agent_phone.sh health
./scripts/lab_agent_phone.sh bond-bmw   # + Host Runbook LAB-REAL-BT-ONEPLUS (Pair-Agent, A2DP)
./scripts/lab_agent_phone.sh rfcomm-probe
```

`prep-sim` kombiniert Forward + Health-Check und triggert BMW-Bond (oder `adb-bt-bmw-pair.sh agent-only`).

Umgebungsvariablen: `ONEPLUS_IP`, `ONEPLUS_ADB_PORT`, `MOBILE_ROOT`, `LAB_AGENT_PORT`.

---

## Bezug zum Sim-Ablauf

| Schicht | Werkzeug |
|---------|----------|
| CSR HU auf `.108` | `bt_host_a2dp.sh`, `bt_pair_agent.py`, `idrivesim-rfcomm-bridge` — [`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md) |
| Handy Bond / SSP | **Lab Agent** `bond-bmw`, Accessibility, oder iDriveLab-Tab **Lab Agent** |
| RFCOMM ch6 | iDriveLab Connect oder `rfcomm-probe` vor dem ersten Sim-Lauf |
| Brücke / Listen | `listen --transport bluez` auf `.187` (SSH-Forward `38306`) |

ACL ohne Bytes / `rfcomm=NOT_SEEN`: [`RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md`](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md).

---

## iDriveLab auf demselben Handy

In der App (Tab **Verbindung → RFCOMM**): Karte **Lab Agent** — Status, **BMW koppeln**, **RFCOMM ch6**.  
Kein `adb forward` nötig; die App spricht Loopback auf dem Gerät.

---

## Was iDriveSim *nicht* im .NET-Code spiegelt

Die Web-HU startet keinen HTTP-Client zum Handy. Lab-Automation bleibt **Shell-Skripte + optional iDriveLab**. Optional später: `doctor`-Subcommand, der `lab_agent_phone.sh health` aufruft.