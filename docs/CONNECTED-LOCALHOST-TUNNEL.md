# Connected / myBMW — Localhost-Tunnel (Etch über TCP)

Stand: 12. Dezember 2026.

**Zweck:** Den **zweiten Transportweg** aus [iDriveLab](https://github.com/MPunktBPunkt/iDriveLab) (ab **0.3.31**, produktiv ab **0.3.32** mit Auto-**Etch-Ping**, `LinkTransport.MYBMW_TUNNEL`) so beschreiben, dass iDriveSim ihn später **nachbilden** oder **gegen den Simulator testen** kann.

**Kurzantwort „Immer Port 4004?“:** Nein. **4004** ist der kanonische **BCL-Etch-Dest-Port** und der häufigste **localhost-TCP-Port** (USB-Pfad). Für **Bluetooth-Car-Apps** nutzt Connected/MyBMW oft **4007** als BT-Proxy; AAIdrive scannt **4004–4008**. Die Ankündigung liefert den **tatsächlichen** `EXTRA_PORT`.

---

## 1. Zwei Wege zum gleichen Etch (Referenzarchitektur)

```mermaid
sequenceDiagram
    participant PhoneApp as iDriveLab / AAIdrive
    participant OEM as MyBMW / Connected
    participant HU as HU oder iDriveSim

    Note over OEM,HU: Pfad A — Forschung (iDriveLab Default)
    PhoneApp->>HU: RFCOMM ch 6/10
    PhoneApp->>HU: BCL INIT, HANDSHAKE, OPEN 4004
    PhoneApp->>HU: BCL DATA (Etch in Payload)
    Note over PhoneApp,HU: sas_certificate → Challenge → sas_login

    Note over OEM,HU: Pfad B — Car-App (AAIdrive, iDriveLab Tunnel)
    OEM->>HU: RFCOMM + BCL (einmal, OEM hält Link)
    OEM->>OEM: TCP listen 127.0.0.1:400x
    OEM-->>PhoneApp: ACTION_CAR_ACCESSORY_ATTACHED
    PhoneApp->>OEM: TCP 127.0.0.1:port (rohes Etch)
    OEM->>HU: weiter über bestehende BCL-Sitzung
```

| Pfad | Wer hält RFCOMM/BCL? | Bytes auf App-Socket | iDriveLab |
|------|----------------------|----------------------|-----------|
| **A — RFCOMM direkt** | `lab.idrive.console` | BCL-Frames → Etch in DATA zu **4004** | Default; **funktioniert mit iDriveSim** (Brücke ch6 → TCP **38306**) |
| **B — myBMW-Tunnel** | MyBMW / Connected | **Nur Etch** (`DEADBEEF` + Länge + Body) | Ab 0.3.31; **gegen iDriveSim heute nicht** (siehe §4) |

Quellen Desk: BMWConnectedAnalysis / IDriveConnectKit (`IDriveConnectionReceiver`, `CarProber` Ports **4004–4008**), iDriveLab-Implementierung `TcpTunnelLink` + `StreamMode.TCP_ETCH`. Ports **4007** (BT-Proxy) / **4008** (ETH): `MusicAppMode.kt` in AAIdrive; Fact-Spine **C-D20/C-D31** in [`iDrive Facts collection.txt`](iDrive%20Facts%20collection.txt).

---

## 2. Was MyBMW auf dem Telefon macht (Pfad B)

1. **Transport:** USB-AOA und/oder **RFCOMM SPP** zur HU (nicht „nur Konto eingeloggt“).
2. **BCL:** Knock/Handshake, Multiplexer, **OPEN 5001** (Watchdog), **OPEN 4004** (Etch), wenn ein Consumer den lokalen Proxy nutzt.
3. **Localhost-Proxy:** TCP auf `127.0.0.1` (Ports siehe Tabelle); übersetzt **rohes Etch** ↔ BCL-DATA `(phone_src, 4004)`.
4. **Broadcast:**  
   `com.bmwgroup.connected.accessory.ACTION_CAR_ACCESSORY_ATTACHED`  
   Extras u. a. `EXTRA_BRAND`, `EXTRA_HOST` (meist `127.0.0.1`), `EXTRA_PORT`, `EXTRA_INSTANCE_ID`.
5. **Security:** `getCertificates` / `signChallenge` bleiben in MyBMW; die Car-App macht **eigene SAS** auf dem Tunnel (`sas_certificate` → 16 B Challenge → `sas_login`).
6. **Nach AUTHENTICATED:** `cds_create` / `cds_getPropertyAsync` wie AAIdrive (iDriveLab Tab **Register lesen**; gleiche Property-Namen wie RFCOMM-Pfad).
7. **0.3.32+ Lebenszeichen:** Direkt nach `TCP_TUNNEL_OPEN` sendet iDriveLab **`rhmi_getCapabilities`** (`LAB_DIAG` → `tunnel_etch_ping`). Erfolg = **eingehende** Bytes vom Proxy (Antwort, Fehler oder SecurityException zählen). **30 s** ohne RX → `LINK_FAULT`.

**Wichtig:** Der Tunnel ist **kein** Ersatz für SAS-PKI. Er ändert nur, **wer** den Bluetooth-Stack hält. Zertifikat-Merge (APP-P7B + Connection-Leaf) bleibt wie bei AAIdrive relevant ([iDriveLab F20-SAS-TECHNICAL-REPORT](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/F20-SAS-TECHNICAL-REPORT.md)).

---

## 3. Port-Tabelle (Desk + AAIdrive + iDriveLab)

| Port | Rolle (Desk) | Typisch wenn |
|------|----------------|--------------|
| **4004** | BCL-Dest Etch; USB-localhost in MyBMW | USB/AOA; Default in iDriveLab-Tunnel-UI |
| **4005–4006** | Weitere Proxy-Instanzen / CarProber | AAIdrive `CarProber.PORTS` |
| **4007** | **ETCH_PROXY_PORT (BT)** laut Analyse | BT-Accessory aktiv |
| **4008** | ETH-Proxy laut `MusicAppMode` | Ethernet-Pfad |
| **5001** | BCL Watchdog (nicht TCP-Tunnel der App) | Hintergrund in BCL |

iDriveLab:

- Default manuell: `127.0.0.1:4004`
- **Scan 4004–8:** erster offener Port (wie `CarProber`)
- **Über Ankündigung:** exakt `EXTRA_PORT`

Am **F20 / iDriveSim RFCOMM-Pfad** bleibt Etch logisch an BCL-**dest 4004** gebunden ([BT-PARAMETERS.md](BT-PARAMETERS.md)); das ist **nicht** derselbe Socket wie `127.0.0.1:4004` auf dem Telefon.

---

## 4. Stand iDriveSim — Tunnel (seit 15.12.2026) vs. RFCOMM

### 4.1 Etch-only Listener (implementiert)

Mit **`IDRIVESIM_TCP_ETCH_TUNNEL=1`** startet `iDriveSim.Web` (und jedes Host mit `AddIDriveSimCore`) einen **rohen Etch-TCP-Listener** auf dem Loopback des Research-Hosts:

| Env | Default | Bedeutung |
|-----|---------|-----------|
| `IDRIVESIM_TCP_ETCH_TUNNEL` | aus | `1` / `true` → Listener an |
| `IDRIVESIM_TCP_ETCH_PORTS` | `4004,4005,4006,4007,4008` | Komma-getrennt (myBMW-Scan-Reihe) |
| `IDRIVESIM_TCP_ETCH_BIND` | `127.0.0.1` | Bind-Adresse |
| `IDRIVESIM_TCP_ETCH_PHONE_SRC` | `10` | BCL-`phone_src` für Stub-Antworten (AAIdrive-Konvention) |

Eingehende Bytes (`DEADBEEF` + Länge + Etch-Body) laufen in dieselbe **`EtchSasStub`**-Pipeline wie BCL-DATA zu **dest 4004**. **Kein BCL** auf diesem Socket — parallel zum RFCOMM-Pfad (:38306).

**Telefon → Host:** MyBMW öffnet den Proxy auf dem **Handy**-Loopback. Am Desk:

```bash
export IDRIVESIM_TCP_ETCH_TUNNEL=1
# idrivesim-web neu starten
scripts/adb-tunnel-reverse.sh   # adb reverse tcp:4007 tcp:4007 …
```

Dann iDriveLab **myBMW-Tunnel** (Scan oder `127.0.0.1:4007`) — gleiche Etch-Semantik wie gegen OEM, SAS/RHMI gegen den Sim-Stub.

`GET /health` meldet `tcpEtchTunnel` und `tcpEtchPorts`. **Hinweis:** RFCOMM und Tunnel gleichzeitig = zwei unabhängige Etch-Sessions; für Vorschau-Tests eher **entweder/oder**.

**Noch nicht:** `ACTION_CAR_ACCESSORY_ATTACHED` / Intent-Port-Ankündigung (§5.2).

---

### 4.2 RFCOMM (unverändert)

Aktueller Real-BT-Pfad ([`bluez-host-bridge.md`](bluez-host-bridge.md), [`LAB-REAL-BT-ONEPLUS.md`](LAB-REAL-BT-ONEPLUS.md)):

```text
Telefon ──RFCOMM ch6──► Host RFCOMM-Brücke ──TCP :38306──► iDriveSim BclSessionRunner (HU-Seite)
```

| Komponente | Heute | Tunnel-Pfad bräuchte |
|------------|--------|----------------------|
| RFCOMM | Ja (`BMW 38304`, ch **6**) | **MyBMW** am Sim — oder Nutzer bleibt bei **RFCOMM direkt** in iDriveLab |
| BCL auf Phone→HU | Ja (iDriveLab INIT/HS/OPEN) | In OEM; nicht in iDriveLab-Tunnel |
| TCP **38306** | HU-BCL-Bytes (intern) | Unverändert HU-seitig |
| TCP **38307** | Lab-Fake-Phone **mit BCL** (`bt_host_fake_phone.py --mode tcp`) | **Nicht** gleichwertig zu `127.0.0.1:4004` **roh Etch** |
| TCP **4004–8** auf dem **Handy** | **Nicht** durch iDriveSim erzeugt | **EtchProxy**-Äquivalent oder Test-Double |
| `ACTION_CAR_ACCESSORY_ATTACHED` | **Nicht** simuliert | Intent für iDriveLab `CarAccessoryListener` |

**Ohne `adb reverse` + `IDRIVESIM_TCP_ETCH_TUNNEL`:** iDriveLab **„myBMW-Tunnel“** findet auf dem Handy **keinen** Listener (MyBMW-Proxy fehlt am CSR-Sim).

**Empfohlen:**

- **Voller BCL-Mitschnitt / Sim-Tuning:** iDriveLab **RFCOMM direkt** ([IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md)).
- **Tunnel-Pfad testen:** §4.1 + `scripts/adb-tunnel-reverse.sh`.

---

## 5. Einbau in iDriveSim — Vorschlag (Backlog)

Ziel: **Pfad B** im Labor testbar machen, ohne echtes Fahrzeug — optional parallel zu RFCOMM.

### 5.1 Minimal (Lab-Host, ohne MyBMW-APK)

1. **Etch-only TCP-Listener** (z. B. `127.0.0.1:4004` … `4008` auf **Host .108** oder LXC), der eingehende `DEADBEEF`-Envelopes in dieselbe **Etch-SAS/RHMI-Stub-Pipeline** speist wie BCL-DATA zu dest 4004 (`EtchSasStub` / `BclSessionHandler`).
2. **ADB reverse / Lab-WLAN:** `adb reverse tcp:4004 tcp:4004` vom OnePlus zum Host-Listener — nur für **Desk-Tests**, kein echter Accessory-Lifecycle.
3. **Klare Trennung in Captures:** Session-Tag `transport=tcp_etch_tunnel` vs. `rfcomm_bcl` (iDriveLab schreibt `TCP_TUNNEL_OPEN` in `events.jsonl`).

**Nicht** ausreichend: allein **38307** erweitern — dort spricht der Fake-Phone bereits **BCL**, nicht rohes Etch.

### 5.2 Parität (näher am Auto)

1. **Accessory-Simulator** (Android-Test-APK oder eingebetteter Dienst): nach lokalem BCL-Mock `ACTION_CAR_ACCESSORY_ATTACHED` mit `EXTRA_PORT` senden; Proxy RFCOMM↔Etch wie Desk **EtchProxyService**.
2. **Port-Auswahl** wie AAIdrive: Ankündigung bevorzugen, sonst Scan **4004–8**.
3. **Strict BCL:** Wenn der Tunnel intern doch BCL zur Brücke nutzt, bleibt `IDRIVESIM_STRICT_BCL=1` auf der **RFCOMM-Seite** der OEM-Sitzung relevant — der **Tunnel-Client** sieht das nicht ([F20-FIELD-PARITY.md](F20-FIELD-PARITY.md)).

### 5.3 Auswertung / Tuning

- iDriveLab-Sessions mit `events.jsonl` → `TCP_TUNNEL_OPEN` vs. `RFCOMM_OPEN`; `ResearchStreamDecoder` Modus `TCP_ETCH` liefert **keine** BCL-Events in `events.jsonl`.
- [`scripts/analyze_idrivelab_session.py`](scripts/analyze_idrivelab_session.py): optional Flag „tunnel ohne BCL erwartet“.
- Capabilities/SAS: gleiche Hashes wie [BT-PARAMETERS.md](BT-PARAMETERS.md) / [ETCH-SAS-STUB.md](ETCH-SAS-STUB.md).

---

## 6. iDriveLab-Referenz (Implementierung)

| Thema | Ort (iDriveLab Repo) |
|--------|----------------------|
| Transportwahl UI | `ConsoleApp.kt` — TransportPicker, TunnelCard |
| TCP-Link | `tunnel/TcpTunnelLink.kt` (30 s RX-Watchdog nach Open) |
| Etch-Ping bei Open | `ConsoleViewModel.sendTunnelEtchPing()` |
| Car-Accessory Intents | `tunnel/CarAccessoryListener.kt` (gleiche Actions wie IDriveConnectKit) |
| Rohes Etch senden/parse | `LinkEncoding.TCP_ETCH`, `StreamMode.TCP_ETCH` |
| Ports Scan | `MyBmwTunnelPorts.PROBE_ORDER` = 4004 … 4008 |

Paket am Telefon: `lab.idrive.console`, Dist-APK wie in [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md).

---

## 7. Verwandte Dokumente

| Dokument | Inhalt |
|----------|--------|
| [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md) | Session-Bundles, RFCOMM-Lab, `linkProfile=idrivesim` |
| [bluez-host-bridge.md](bluez-host-bridge.md) | RFCOMM ch6, TCP **38306/38307** |
| [BT-PARAMETERS.md](BT-PARAMETERS.md) | BCL OPEN 4004, Etch-Framing |
| [ETCH-SAS-STUB.md](ETCH-SAS-STUB.md) | HU-Stub, Reply `(phone_src, 4004)` |
| [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md) | `IDRIVESIM_STRICT_BCL`, SAS-Policies |
| [iDrive Facts collection.txt](iDrive%20Facts%20collection.txt) | C-D20–D25, Proxy-Ports 4007/4008 |

---

## 8. Kurz-Checkliste „Tunnel am Simulator“

1. **MyBMW** mit Sim **BT verbunden** und Car-Accessory **ATTACHED**? (sonst kein `127.0.0.1:400x`)
2. iDriveLab **Über Ankündigung** oder **Scan** statt blind 4004?
3. Bis iDriveSim §5 umgesetzt ist: **RFCOMM direkt** für Sim-Runs verwenden.
4. Session hochladen: enthält `TCP_TUNNEL_OPEN` **ohne** `HANDSHAKE`/`OPEN` → erwartetes Bild für Pfad B; Sim-Tuning dann gegen **Etch-only**-Listener, nicht gegen 38306-BCL allein.