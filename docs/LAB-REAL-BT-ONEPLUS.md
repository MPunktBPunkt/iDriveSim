# Lab: Real Bluetooth — OnePlus + CSR HU (2026-12-11)

Operator runbook after a successful **paired + connected + BCL** session.  
**HU stick:** `00:1A:7D:DA:71:02` (CSR, `BMW 38304`, CoD `0x340408`) on **`root@192.168.178.108`**.  
**Phone:** OnePlus 12 `AC:C0:48:5E:CB:20` — *Reset-Handy 2026-12-13: OnePlus 7T **HD1900**, BT `48:01:C5:6A:4A:1C`, siehe [LAB-PHONE-ADB-CAPABILITIES.md](LAB-PHONE-ADB-CAPABILITIES.md).*  
**Preview:** `http://192.168.178.187:38304/` (CT 100, **not** on `.108`).

Phone ↔ HU is **RF only** (Bluetooth). The preview URL is HTTP on `.187`; pairing does not use an IP to the stick.

---

## Architecture (what is *not* the problem)

| Component | Where it runs | Notes |
|-----------|---------------|--------|
| CSR USB stick | Proxmox **host** `.108` | **Not** passed into LXC; only `ttyACM*`/`ttyUSB*` go to CT 100/102 for ESP serial |
| `bluetoothd` + bridge | Host `.108` | `idrivesim-rfcomm-bridge`, TCP `127.0.0.1:38306/38307` |
| iDriveSim.Web Real BT | CT **`.187`** | SSH to `.108`, local forward `38306` → host bridge |
| PipeWire in LXC 120 | Container only | Does **not** register A2DP for the CSR on the host |

---

## Root causes we hit (symptom → fix)

| Symptom | Cause | Fix |
|---------|--------|-----|
| Gekoppelt, **nicht verbunden**; `journalctl -u bluetooth`: `a2dp-source profile connect failed: Protocol not available` | Host had **only** `bluetoothd` — no A2DP stack for Android “car connect” | **`/opt/idrivesim/bt_host_a2dp.sh start`** (PipeWire + WirePlumber as **root**, `XDG_RUNTIME_DIR=/run/user/0`) |
| Apps off, Handy kann BMW nicht verbinden | A2DP daemon stopped or ACL down | `bt_host_a2dp.sh start`, dann in **Android-BT-Einstellungen** „Verbinden“ (nicht nur gekoppelt); ggf. Host: `bluetoothctl connect` nach `select 00:1A:7D:DA:71:02` |
| Zwei „BMW 38304“ / falsches Gerät | ESP + CSR oder Intel mit BMW-Alias | **Nur** CSR = `BMW 38304`; Intel **`C0:B8:83:…` aus**; kein `hci_tcp_bridge` / vhci als zweites HU |
| Alias `class` / CoD `0x400104` | Falscher `hciconfig name class` oder `car_audio`-Pair-Agent überschreibt CoD | `bt_host_identity.py pin`; Pair-Agent **`none:BMW 38304`** (nicht `car_audio` auf CSR) |
| iDriveSim hängt bei „Verbindung wird aufgebaut…“ | ACL ok, aber Phone sendet nur **56-B DEADBEEF knock**, kein **BCL INIT** | Eligibility: CoD + Name + **A2DP connected** (`/fd` unter Device in D-Bus); dann **MyBMW → AAIdrive**; Vorschau **OnePlus 12** drücken |
| `listen` / ACL-Connect scheitert | `bluetoothctl connect` ohne vorheriges `select` auf CSR | Fix in `BlueZHostBridgeController`: `select` + `connect` in **einer** Session (ab 2026-12-11) |
| Bridge systemd restart loop | `ExecStartPre` identity pin exit 2 unter `btmgmt`-Rennen | Deploy: **`ExecStartPre=-`** + `--wait 15`; Adapter **`BT_ADAPTER=00:1A:7D:DA:71:02`** |

See also: [`DEADBEEF_ELIGIBILITY.md`](DEADBEEF_ELIGIBILITY.md), [`USB-IDENTITY.md`](USB-IDENTITY.md).

---

## Before every phone test

**Handy (OnePlus):** Lab Agent installiert (`mobile/android-lab/scripts/adb-agent-install.sh`) — iDriveLab-Karte **Lab Agent** oder `idrivesim/scripts/lab_agent_phone.sh bond-bmw`. Doku: [`LAB-AGENT-PHONE.md`](LAB-AGENT-PHONE.md).

**Host (`.108`):**

Run on **`root@192.168.178.108`**:

```bash
# 1) A2DP (mandatory for Android "connected")
/opt/idrivesim/bt_host_a2dp.sh start

# 2) HU identity
python3 /opt/idrivesim/bt_host_identity.py pin \
  --adapter 00:1A:7D:DA:71:02 --class 0x340408 --name "BMW 38304" --wait 5

# 3) Intel off, CSR discoverable
busctl set-property org.bluez /org/bluez/hci0 org.bluez.Adapter1 Powered b false 2>/dev/null || true
busctl set-property org.bluez /org/bluez/hci1 org.bluez.Adapter1 Discoverable b true
busctl set-property org.bluez /org/bluez/hci1 org.bluez.Adapter1 Pairable b true

# 4) Pair agent (Numeric Comparison → auto-yes on host)
pkill -f bt_pair_agent.py 2>/dev/null || true
python3 /opt/bt-analyzer/bt_pair_agent.py --open-window 1200
nohup python3 /opt/bt-analyzer/bt_pair_agent.py \
  --adapter='00:1A:7D:DA:71:02=none:BMW 38304' \
  --adapter='C0:B8:83:34:F4:62=phone:BT-Analyzer-PhoneUSB' \
  --mode always --capability DisplayYesNo \
  >/tmp/idrivesim-pair-agent.log 2>&1 &

# 5) Bridge
systemctl restart idrivesim-rfcomm-bridge.service
systemctl is-active idrivesim-rfcomm-bridge
```

Optional A2DP-only WirePlumber drop-in (already on lab host):

`/etc/wireplumber/wireplumber.conf.d/51-idrivesim-a2dp-only.conf` — roles `a2dp_sink` + `a2dp_source` only.

Deploy helper from repo:

```bash
BT_ADAPTER=00:1A:7D:DA:71:02 scripts/deploy_bt_host_bridge.sh
scp scripts/bt_host_a2dp.sh root@192.168.178.108:/opt/idrivesim/
```

---

## Phone + preview flow (happy path)

1. **Pairing** (once): Handy BMW **vergessen** falls nötig → nur **`00:1A:7D:DA:71:02`** koppeln → Passkey am Handy bestätigen.
2. **Bluetooth verbunden** (Android-Einstellungen): **MyBMW/AAIdrive nicht nötig** für diesen Schritt — „Verbinden“ tippen bis **verbunden**; Host-Check:
   ```bash
   printf 'select 00:1A:7D:DA:71:02\ninfo 48:01:C5:6A:4A:1C\n' | bluetoothctl | grep Connected
   # Connected: yes + busctl tree …/dev_AC_…/fdN
   ```
3. **Apps:** MyBMW öffnen → Auto verbunden → **AAIdrive** öffnen.
4. **Vorschau** `http://192.168.178.187:38304/`: **Medien → OnePlus 12 → OK** (~120 s warten, nicht abbrechen).
5. Erwartung: Bridge-Log `spp_newconn` → **INIT** / HS (nicht nur Knock-Schleife); UI verlässt `bluetooth.connecting`.

CT 100 env (reference):

- `IDRIVESIM_REAL_BT=1`
- `BT_ADAPTER=00:1A:7D:DA:71:02`
- `BT_HOST_SSH=root@192.168.178.108`
- `IDRIVESIM_PEER_ONEPLUS=48:01:C5:6A:4A:1C` (OnePlus 7T; **aktiv** seit 2026-12-14)

---

## Quick verification

| Check | Command / signal |
|-------|-------------------|
| A2DP stack | `/opt/idrivesim/bt_host_a2dp.sh status` → `running` |
| ACL + A2DP | `Connected: yes`, D-Bus `…/dev_AC_C0_48_5E_CB_20/fd*` |
| Bridge | `journalctl -u idrivesim-rfcomm-bridge -f` → `spp_newconn`, `piping` |
| Knock-only loop | `pipe_closed` every ~9 s, **no** BCL Active → eligibility / apps order |
| Fake phone (no handset) | `python3 /opt/idrivesim/bt_host_fake_phone.py --mode tcp --profile hs --port 38307` |

---

## After host reboot

```bash
ssh root@192.168.178.108 '/opt/idrivesim/bt_host_a2dp.sh start'
# then bridge + pin + pair agent as above
```

---

## bt-analyzer hci-agent (optional lab ESP)

Build env `hci-agent-esp32`: add `+<net/WireGuardTransport.cpp>` and `lib_ignore = esp_wireguard` in `platformio.ini` (stub WG off).