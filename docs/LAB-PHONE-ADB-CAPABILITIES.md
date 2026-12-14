# Lab-Handy: ADB-Fähigkeiten (OnePlus 7T) — iDriveSim-Bezug

Stand **2026-12-13**. Beschreibt, was **Cursor / ADB auf dem Research-Host** mit dem dedizierten Lab-Telefon kann — unabhängig von BCL/RFCOMM, aber **ergänzend** zu Real-BT und iDriveLab-Inbox.

**Kanonische Quelle (wird mit dem Lab gepflegt):**  
`/home/martin/projects/mobile/android-lab/CAPABILITIES.md`

**Verwandt:** [LAB-REAL-BT-ONEPLUS.md](LAB-REAL-BT-ONEPLUS.md) · [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md) · [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) · `ideas/android-hilfsapp.md`

Legende: **TESTED** · **FACT** · **BLOCKED** · **UNKNOWN**

---

## Warum iDriveSim das braucht

| iDriveSim-Thema | Nutzen ADB am Handy |
|-----------------|---------------------|
| Real BT / CSR `BMW 38304` | BT **an**, Settings/DevicePicker öffnen; **kein** Ersatz für ACL/Pairing |
| `IDRIVESIM_PEER_ONEPLUS` | MAC des **aktuellen** Handys setzen (nach Factory-Reset oft neue BDADDR) |
| iDriveLab-Sessions | APK deployen, Logcat/Screenshots während RFCOMM-Tests |
| **Lab Agent** (Bond/RFCOMM) | [LAB-AGENT-PHONE.md](LAB-AGENT-PHONE.md), `scripts/lab_agent_phone.sh`; iDriveLab-Karte auf dem Handy |
| myBMW-Tunnel (Desk) | `adb reverse` laut [CONNECTED-LOCALHOST-TUNNEL.md](CONNECTED-LOCALHOST-TUNNEL.md) |
| Feldtuning / Evidence | `dumpsys battery`, CPU/RAM, Speicher frei, WLAN-IP |

**ADB steuert nicht** den Bluetooth-Strom zum Sim (RFCOMM ch6). Das läuft **Handy ↔ `root@192.168.178.108`**; iDriveSim spricht die Brücke per SSH/TCP `:38306`.

---

## Umgebung

| Komponente | Wert |
|------------|------|
| Research-Host (Cursor) | LXC **DebianCursor** CT 100, `192.168.178.187` |
| BlueZ / CSR / USB-Handy | Proxmox **`root@192.168.178.108`** |
| iDriveSim-Vorschau | `http://192.168.178.187:38304/`, User-Unit `idrivesim-web.service` |
| Android-Lab-Workspace | `/home/martin/projects/mobile/android-lab/` |

---

## Lab-Gerät (FACT)

| Feld | Wert |
|------|------|
| Modell | OnePlus **HD1900** (7T) — *Doku älterer Sessions: OnePlus 12 `AC:C0:…`* |
| Android / SDK | **12** / **31**, Build `HD1900_11_F.22` |
| ADB-Serial | **`e095fdd8`** |
| WLAN | **`192.168.178.43/24`** |
| Bluetooth-MAC | **`48:01:C5:6A:4A:1C`** |
| USB | `22d9:2765` (OnePlus/OPPO) |

**iDriveSim env:** `IDRIVESIM_PEER_ONEPLUS=48:01:C5:6A:4A:1C` in `~/.config/systemd/user/idrivesim-web.service` (**gesetzt** 2026-12-14; ersetzt OnePlus-12-MAC `AC:C0:48:5E:CB:20`). Übersicht aller Lab-Wege: `mobile/android-lab/LAB-MOEGLICHKEITEN.md`.

---

## ADB-Zugang

### WLAN-Debugging — **TESTED** (bevorzugt)

```bash
# Port bei Bedarf: nmap -Pn -p 35000-45000 --open 192.168.178.43
adb connect 192.168.178.43:40777
DEV=192.168.178.43:40777
```

Helfer: `mobile/android-lab/scripts/adb-wlan-connect.sh` · Log `mobile/android-lab/logs/wlan-adb-2026-12-13.txt`

### USB-ADB — **teilweise TESTED**

Durchreichung Proxmox → CT 100; Device-Nummer am Bus wechselt; kollidiert mit Host-`adb`. Helfer Host: `/usr/local/sbin/sync-oneplus-usb-to-ct.sh`.

**ADB-Key** `~/.android/adbkey` auf `.187` nicht rotieren (RSA am Handy).

---

## Fähigkeiten-Matrix

### System & Diagnose — **TESTED** (WLAN)

| Fähigkeit | ADB / Befehl | Status |
|-----------|--------------|--------|
| Shell, getprop | `adb shell getprop …` | TESTED |
| Uptime / Load | `uptime`, `dumpsys cpuinfo`, `top` | TESTED |
| RAM | `/proc/meminfo`, `dumpsys meminfo` (~7,6 GiB) | TESTED |
| Speicherplatz | `df` `/storage/emulated` (~95 GiB, ~87 GiB frei) | TESTED |
| Akku | `dumpsys battery` (USB/PlugType) | TESTED |
| WLAN-IP | `ip -4 addr show wlan0` | TESTED |
| Logcat | `logcat -d -t N` | TESTED |

### Dateien & Medien — **TESTED** / **BLOCKED**

| Fähigkeit | Status | Anmerkung |
|-----------|--------|-----------|
| push/pull `/sdcard`, `Download/` | TESTED | Session-Artefakte, Test-APKs |
| Screenshot PNG 1080×2400 | TESTED | `exec-out screencap -p` |
| Screenrecord MP4 | BLOCKED | `screenrecord` auf Gerät nicht verfügbar |
| scrcpy | BLOCKED | nicht in CT/PVE-Repos installiert |
| Fremde App-`/data` | BLOCKED | ohne Root |

### Apps — **TESTED** / **UNKNOWN**

| Fähigkeit | Status |
|-----------|--------|
| `pm list packages`, `am start` (Settings, …) | TESTED |
| `adb install` / `uninstall` (z. B. AAIdrive, iDriveLab APK) | UNKNOWN (prinzipiell über WLAN) |
| MyBMW / AAIdrive per Intent starten | UNKNOWN (sinnvoll für Real-BT-Flow) |

### GPS / Sensoren — **FACT** / **BLOCKED**

| Fähigkeit | Status |
|-----------|--------|
| GPS/GNSS Hardware | FACT |
| Lat/Lon per `adb shell` | BLOCKED bei Standort aus (`location_mode=0`) |
| `dumpsys sensorservice` (Accel, Mag, …) | FACT (Liste/Events, keine Kalibrier-Claims) |

### Bluetooth (ADB-Seite) — **TESTED** / **teilweise**

| Fähigkeit | Status | Anmerkung |
|-----------|--------|-----------|
| BT ein/aus | TESTED | `svc bluetooth enable` / `disable` |
| MAC, Name, Bonded-Liste, **Bond Events** lesen | TESTED | `dumpsys bluetooth_manager` (inkl. `BOND_STATE_BONDING` / Abbruch) |
| BT-Settings / Geräteauswahl öffnen | TESTED | Oplus → `Discovering: true`; BMW-Zeile per UI-Dump **TESTED** |
| Scan ohne UI | BLOCKED | `cmd bluetooth_manager` ohne Shell-Befehle |
| „Gefundene Geräte“-Liste auslesen | BLOCKED | nicht zuverlässig per dumpsys; UI-Dump wenn entsperrt |
| **BMW 38304** koppeln (Automation) | **teilweise TESTED** | [`mobile/android-lab/AGENT-APK.md`](../../mobile/android-lab/AGENT-APK.md) + `adb-bt-bmw-pair.sh`; iDriveLab-Plan [`idrivelab/docs/LAB-AGENT-IDRIVELAB.md`](../../idrivelab/docs/LAB-AGENT-IDRIVELAB.md) |
| Verbinden / RFCOMM / iDriveSim | nicht über ADB | Runbook [`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md), Verbindungsfallen [`RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md`](RECOMMENDATION-IDRIVELAB-SIM-CONNECT.md) |
| HCI-Snoop-Datei pullen | BLOCKED | Entwickleroption aktiv, `adb pull` von `btsnoop_hci.log` verweigert; Host-Capture siehe [`BLUETOOTH-CAPTURE.md`](BLUETOOTH-CAPTURE.md) |

### BlueZ-Host (`.108`) — sichtbare Geräte (2026-12-13)

| MAC | Rolle |
|-----|--------|
| `00:1A:7D:DA:71:02` | **BMW 38304** (CSR, iDriveSim-HU) |
| `C0:B8:83:34:F4:62` | BT-Analyzer-PhoneUSB |
| `68:B6:B3:2B:C5:69` | `ftms-recreate` (Umgebung) |
| `48:01:C5:6A:4A:1C` | Lab-OnePlus — auf Host **not available** bis gekoppelt |

---

## Typische Befehle (Copy-Paste)

```bash
DEV=192.168.178.43:40777
adb connect "$DEV"

adb -s "$DEV" shell svc bluetooth enable
adb -s "$DEV" shell wm dismiss-keyguard
adb -s "$DEV" shell am start -n com.oplus.wirelesssettings/com.android.settings.bluetooth.DevicePickerActivity

adb -s "$DEV" install -r /pfad/zur.apk
adb -s "$DEV" logcat -d -t 100 > /tmp/lab-logcat.txt
adb -s "$DEV" exec-out screencap -p > /tmp/lab-screen.png
```

---

## Lab-Zugang & Display aus

| Eintrag | Wert |
|---------|------|
| **Geräte-PIN / SIM-PIN** (Lab) | **`200781`** — **dieselbe PIN** für Entsperren und SIM; Agent-Zugriff 2026-12-14 erst nach PIN-Eingabe |

**Steuerung ohne leuchtendes Display:** Shell/BT/push/logcat **ohne** PIN möglich (Dozing). **Entsperrte UI / voller Agent-Zugriff:** PIN **`200781`**. Details + `input text`-Sequenz: `mobile/android-lab/CAPABILITIES.md` §7–8.

---

## Lab-Grenzen (Cursor)

Erlaubt: Diagnose, APKs, Logcat, Dateitransfer, Screenshots, App-Steuerung im Rahmen des Lab-Handys.

Nicht: Bootloader unlock, Flash/Recovery, Root, absichtlicher Factory Reset, Partitionen.

---

## Pflege

Änderungen am Telefon oder neu **TESTED**-Funktionen zuerst in  
`projects/mobile/android-lab/CAPABILITIES.md` eintragen; dieser Abschnitt verweist darauf und ergänzt nur **iDriveSim-Kontext**.