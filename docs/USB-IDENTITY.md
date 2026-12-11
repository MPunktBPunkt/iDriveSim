# USB-Identität im Labor

USB-Port, `ttyACM`-Nummer, `hci`-Index und `/dev/bus/usb/002/046` ändern sich, wenn ein Stick umgesteckt wird oder der Rechner neu startet. Daran darf kein Projekt hängen. Diese Datei ist die gemeinsame Regel, auch für ESP, Zigbee und den CSR-Stick. Dieselbe Fassung liegt auf dem Proxmox-Host unter `/opt/idrivesim/USB-IDENTITY.md`.

## Bluetooth

| Was bleibt | Was sich ändert |
|---|---|
| Adresse `00:1A:7D:DA:71:02` | `hci0` / `hci1` |
| Name `BMW 38304` | sysfs-Pfad, z. B. `2-3.3.3` |
| Klasse `0x340408` | `/dev/bus/usb/002/NNN` |

iDriveSim wählt den Stick über `BT_ADAPTER`. Die RFCOMM-Bridge setzt Name und Klasse bei jedem Start auf genau diese Adresse (`ExecStartPre` in `idrivesim-rfcomm-bridge.service`). Der Container braucht den Stick nicht als Device-Passthrough. BlueZ läuft auf `root@192.168.178.108`, die Vorschau spricht per SSH damit.

Prüfen und nachziehen, ohne Portnummern zu suchen:

- Debug-Tab der Vorschau: **Hardware scannen**, bei abweichender Klasse **Klasse und Name setzen**.
- Auf dem Host:

```bash
python3 /opt/idrivesim/bt_host_identity.py scan --adapter 00:1A:7D:DA:71:02
python3 /opt/idrivesim/bt_host_identity.py pin --adapter 00:1A:7D:DA:71:02
```

Eine Computer-Klasse (zum Beispiel `0x400104`) lässt AAIdrive beim Klopfen stehen. Es kommt dann kein `INIT`.

**Android „gekoppelt, nicht verbunden“:** Auf dem BlueZ-**Host** (nicht im LXC) muss A2DP für den CSR registriert sein — sonst `a2dp-source profile connect failed: Protocol not available`. Vor Phone-Tests: `scripts/bt_host_a2dp.sh start` auf `root@192.168.178.108`. Vollständiger Ablauf: [`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md).

**Nur ein Adapter darf den Namen `BMW 38304` tragen.** Früher haben CSR-Stick und ESP parallel dieselbe Anzeige genutzt — dann koppelt das Telefon zum falschen Gerät, bleiben Geister-Bonds in BlueZ (`bluetoothctl devices` zeigt zwei „BMW 38304“), und Verbindungen von der HU scheitern ohne ACL/SPP. Der HU-Stick ist `00:1A:7D:DA:71:02`; ESP und andere Adapter heißen z. B. `BT-Analyzer-Phone`. Ist der ESP aus, alte Einträge wie `C8:C9:A3:CB:7B:0A` trotzdem entfernen:

```bash
bluetoothctl <<'EOF'
select 00:1A:7D:DA:71:02
devices
quit
EOF
bluetoothctl <<'EOF'
select C0:B8:83:34:F4:62
remove C8:C9:A3:CB:7B:0A
remove 00:1A:7D:DA:71:02
quit
EOF
```

Auf dem Telefon alle alten „BMW“-Einträge löschen, dann genau eine sichtbare `BMW 38304` koppeln.

Die Adresse der laufenden Vorschau steht in `BT_ADAPTER` in `~/.config/systemd/user/idrivesim-web.service`. Nach einer Änderung dort: `systemctl --user daemon-reload` und `systemctl --user restart idrivesim-web.service`. Der Neustart trennt die Telefonsitzung. Der Debug-Tab ändert die Adresse nicht, er prüft und setzt Klasse und Name.

## Serielle Sticks (ESP, Zigbee, Adapter)

Stabil ist `/dev/serial/by-id/…` auf dem Proxmox-Host. Die Debug-Karte listet die aktuelle Zuordnung `tty… ← by-id-Name`. Nach dem Aufbau am 10.12.2026 hingen diese drei Namen am Host. Die tty-Spalte ist nur der Stand danach und kein Vertrag:

| Stabiler Name | damals |
|---|---|
| `usb-1a86_USB_Single_Serial_54CE025095-if00` | `ttyACM0` |
| `usb-1a86_USB_Single_Serial_54CE026242-if00` | `ttyACM1` |
| `usb-Silicon_Labs_CP2104_USB_to_UART_Bridge_Controller_0258691B-if00-port0` | `ttyUSB0` |

Nicht fest verdrahten:

- `/dev/ttyACM0`, `/dev/ttyUSB0` und jede andere tty-Nummer
- `/dev/bus/usb/N/N`
- `/dev/usbmonN`
- eine hci-Nummer

Wenn ein Container die Schnittstelle braucht, den by-id-Pfad durchreichen. Die tty-Nummer darf nach dem nächsten Umstecken woanders liegen.

## Nach dem Umstecken

1. Debug-Tab öffnen und **Hardware scannen**.
2. Steht der Stick auf der konfigurierten Adresse und die Klasse weicht ab: **Klasse und Name setzen**.
3. Fehlt der Stick: Stecker und Hub prüfen. Eine neue hci-Nummer ist in Ordnung, solange die Adresse dieselbe ist.
4. Serielle Projekte auf den by-id-Namen umstellen, wenn sie noch eine tty-Nummer eingetragen haben.

`/dev/sda`, `/dev/sg0`, `/dev/usbmon2` und eine alte Nummer unter `/dev/bus/usb/` in der LXC-Konfiguration sind keine iDriveSim-Geräte. Fehlen sie auf dem Host, können sie den nächsten Containerstart aufhalten und gehören aus der Konfiguration, sobald kein anderes Projekt sie benutzt.
