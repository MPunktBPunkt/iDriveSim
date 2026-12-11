# Bluetooth-Aufzeichnung in der .NET-Web-HU

Mit **Debug → Bluetooth-Aufzeichnung** lässt sich unterscheiden, ob beim Verbindungsflackern der Bluetooth-Link, der serielle Kanal oder erst die App-Sitzung abbricht. Die Aufnahme beobachtet den vorhandenen Datenverkehr. Sie koppelt kein Gerät, startet keine Wiedergabe und sendet keine Testnachricht. **Eine reale Abnahme mit Handy oder Fahrzeug wurde hier nicht durchgeführt.** Der B3-Vergleich unten stammt aus einem früheren Feldmitschnitt.

**Phone-seitige Sessions (RFCOMM→BCL→Etch):** Die Android-App [iDriveLab](https://github.com/MPunktBPunkt/iDriveLab) speichert den Socket-Strom in `packets.bin` und lädt Bundles nach `~/idrive-lab/inbox/` hoch — Format und Sim-vs.-F20-Vergleich: [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md). Ergänzt diese Web-HU-Aufzeichnung (HCI + Bridge), ersetzt sie nicht.

## Einen Lauf aufzeichnen

1. Die laufende .NET-Web-HU direkt auf `http://127.0.0.1:38304` öffnen (ggf. den tatsächlichen Web-Port verwenden). Für einen entfernten Simulator auf dem Bedienrechner `ssh -N -L 127.0.0.1:38304:127.0.0.1:38304 benutzer@simulator` öffnen, dann dieselbe lokale URL verwenden. Ziel dieses Tunnels ist die **Web-HU**, nicht der Bluetooth-Adapter. Kein Reverse-Proxy, öffentlicher Listener oder eingebetteter Debug-Tab ist für den Capture-Zugriff nötig.
2. **Vor** Verbindungsbeginn „Aufzeichnung starten“. Run-ID, HCI- und Bridge-Status getrennt kontrollieren. Die HCI-Quelle wird erst bei Bedarf gestartet; das Lesen der Debug-Ansicht startet keine Aufnahme. Der Mitschnitt der Bridge hängt am vorhandenen Transport und benötigt keinen zweiten RFCOMM-/TCP-Listener. Start mitten in einer Sitzung kann Bytes sichern, aber der Decoder kennt dann möglicherweise weder Framegrenze noch Kanalöffnung, Anfrage oder Music-Handle. Fehlende Vorgeschichte wird nicht rekonstruiert.
3. Während des Versuchs kurze Marker setzen, z. B. `Verbindung angefordert`, `Titel A`, `OK einmal`, `Anzeige grau`. Ein Marker dokumentiert die Beobachtung des Bedieners, keine Antwort der Gegenstelle. Im Debug-Tab nach Richtung und Schicht filtern; „Pause“ und „Clear view“ wirken nur auf die Anzeige. Die Ansicht zeigt die jüngsten bis zu 200 Ereignisse, nicht das vollständige Journal.
4. „Stoppen“ und die Auswertung abwarten. Die HCI-Dekodierung kann jetzt ältere Paketereignisse ergänzen. Endstatus, Drop-Zähler und Quellenhinweise lesen; `partial` bedeutet, dass auch ein lesbarer Bericht keinen vollständigen Mitschnitt belegt. Ein neuer Start bekommt ein eigenes Verzeichnis.

### Voraussetzungen der zwei Quellen

- **HCI (Host Controller Interface):** Im Real-BT-Betrieb (`IDRIVESIM_REAL_BT=1`) den bereits vorgesehenen Linux-/BlueZ-Host (`BT_HOST_SSH`) und die Adapteradresse (`BT_ADAPTER`) verwenden. Für Fernbetrieb müssen der SSH-Hostschlüssel bereits bekannt und nichtinteraktive Anmeldung möglich sein. Für den lokalen Linux-Host unterstützt der HCI-Recorder `BT_HOST_SSH=local`. Auf dem BlueZ-Host werden Python **3.7+**, lesbares Bluetooth-sysfs sowie bestehender Zugriff auf den Monitor-Socket benötigt. Keine Installation oder Rechteänderung durch den Recorder.
- Der Recorder benutzt **nicht** das `btmon`-CLI mit einem vermeintlichen Dateifilter. Der passive Linux-Socket `HCI_CHANNEL_MONITOR` empfängt zunächst controllerübergreifend. Die Quelle löst die konfigurierte Adresse eindeutig auf `hciN` auf und filtert die Datensätze **vor** SSH-Ausgabe und Speicherung auf diesen Index. Adapterverlust oder Neuzuordnung, gemeldete Drops und fehlende Stop-Bestätigung sind Lücken. Ungemeldete Kernel-Drops sind nicht auszuschließen. Bei SSH läuft kein Rohdatei-Export auf dem BlueZ-Host; die empfangenen Daten werden auf dem Simulatorhost gespeichert.
- **RFCOMM-Bridge:** Die bestehende [BlueZ-Brücke](bluez-host-bridge.md) liefert den seriellen Datenstrom (Serial Port Profile, SPP). `origin=bluez-bridge` allein beweist kein Handy: Das `piping`-Protokoll der Brücke muss für den Abnahmelauf RFCOMM statt Labor-TCP zeigen. Der Transportstatus in der .NET-Debug-UI und `media.phoneSession` beschreiben die App-Sitzung, nicht den Zustand sämtlicher Bluetooth-Profile.
- **Dekodierung:** Der native Offline-Decoder liest gespeichertes btsnoop. Ein lokal **bereits vorhandenes** TShark kann beim Stop zusätzliche registrierte Profilfelder liefern oder als Offline-Fallback dienen. Es ist kein Aufnahmetreiber. Fehlen Werkzeug, Felder oder Kanalaufbau, die gemeldete Decoderabdeckung beachten; „nicht dekodiert“ ist nicht „nicht übertragen“.
- Ältere `btmon`-Versionen (z. B. BlueZ 5.79) können Records über 1490 Bytes nicht lesen. Das ist ein Leselimit, kein btsnoop-Formatlimit: Der Recorder speichert diese Records vollständig.

## Dateien und Integrität

`IDRIVESIM_CAPTURE_DIR` bezeichnet das lokale Basisverzeichnis **auf dem Simulatorhost**. Standard ist `.lab-logs/bluetooth/<Run-ID>/` (der letzte Bestandteil wird je Lauf erzeugt). Das Verzeichnis muss beschreibbar, außerhalb von `wwwroot` und außerhalb sonstiger statischer Freigaben liegen. Rohmaterial kann Gerätekennungen, Authentisierungsdaten, Musik- und Medieninhalte enthalten. Einen nicht freigegebenen lokalen Ordner mit passenden Dateirechten verwenden; keine Rohdateien in Tickets, Git oder Webfreigaben legen.

- `manifest.json`: Schema, Run-ID, tatsächlicher Hosting-Build (Version und Modul-ID), UTC-Grenzen, Adapter und Quellenstatus, bekannte Lücken, Decoderangaben und Bytebudgets. Bei Start: `state=recording`, `finalized=false`, keine Endzeit oder Dateihashes. **Nach Absturz ist dies kein abgeschlossener Lauf.** Beim Stop wird das Manifest atomar ersetzt. `finalized=true` heißt nur, dass die Inventur abgeschlossen wurde; erst `state` unterscheidet `partial` von `complete`.
- `raw/`: lokale HCI-/Bridge-Rohartefakte; je Bridge-Verbindung und Richtung eine Datei (`<Verbindungs-ID>.phone-to-hu.bin` bzw. `.hu-to-phone.bin`). HCI-Paketverweise wie `packet:42` gelten für die HCI-Datei desselben Laufs; `raw/…@offset+länge` bezieht sich auf genau die genannte Richtungsdatei. Beim Wiederverbinden ändern sich die Verbindungs-ID und der Offset beginnt erneut bei null.
- `events.jsonl`: vollständige **publizierte** Ereignisse, je eine UTF-8-JSON-Zeile. Die Sortierung verwendet die unveränderte Quell-UTC und bei Gleichstand die Eingangssequenz. Die HCI-Zeit stammt vom Empfang im BlueZ-Hostprozess, Bridge, UI und Marker nutzen die .NET-Uhr. Der Uhrvergleich beim Start nennt Host-minus-lokal und eine ±-Schätzung, falls bestätigt. Er korrigiert die Zeiten nicht und misst weder Warteschlangenlatenz noch spätere Drift.
- `diagnose.md`: letzter belegter Schritt je Schicht, erste Auffälligkeit, Watchdog-, Audio- und Eingabebelege. Authentisierung erscheint als Protokollmetadaten, nicht als Schlüssel, Challenge oder Signatur. Fachliche Metadaten wie App-/Titeltexte und selbst eingegebene Marker können dennoch privat sein.

Standardlimits: **128 MiB HCI**, davon unabhängig **128 MiB für alle Bridge-Verbindungen und beide Richtungen zusammen**, sowie **64 MiB Timeline**. Beim zeitlichen Umsortieren können Spool und fertige Timeline gleichzeitig jeweils bis zu 64 MiB benötigen. Das sind keine globalen Plattenlimits: Manifest, Diagnose, Dateisystem-Overhead und andere Läufe kommen hinzu. Bei erschöpftem Budget ist der aufgezeichnete Teil auswertbar, fehlende Daten bleiben fehlend.

Das Stopmanifest enthält in `artifacts` für alle gespeicherten Rohdateien sowie `events.jsonl` und `diagnose.md` relative Pfade, tatsächliche Bytezahlen und SHA-256. Ein Hash belegt die vorliegenden Bytes, nicht einen verlustfreien Transport. Beispiel zur Nachprüfung unter Linux **im Laufverzeichnis**, falls `jq` und `sha256sum` bereits vorhanden sind:

```sh
jq -r '.artifacts[] | "\(.sha256)  \(.path)"' manifest.json | sha256sum --check
```

### Lokale API

[CaptureApi](../src/iDriveSim.Web/Api/CaptureApi.cs) bietet unter `/api/capture` ausschließlich `GET status`, `GET events` (jüngster Ausschnitt), `GET report` (Markdown; `204` ohne Bericht) sowie `POST start`, `POST stop`, `POST marker`. Alle POSTs erfordern `X-iDriveSim-Capture: 1`; Marker zusätzlich `Content-Type: application/json`, z. B. `{"label":"OK einmal"}` (1–80 Zeichen, keine Steuerzeichen, höchstens 1024 Request-Bytes). `409` heißt: Marker nicht aufgezeichnet. Es gibt **keine API zum Lesen oder Herunterladen von Rohmaterial**. Der Zugriff erfordert einen lokalen Socket-Peer und lokalen Hostnamen bzw. Loopback-IP; fremde Browserursprünge oder Proxy-Header werden abgewiesen.

## Einen Befund lesen

Die Quellen beantworten verschiedene Fragen. Zum Beispiel belegt `av_playerStateChanged(PLAY)` eine App-Nachricht, nicht ein Audiopaket:

- **Controller und Transportprofile:** HCI-Verbindungs-, Authentisierungs- und Trennereignis → SDP-Dienstsuche und L2CAP-Kanal → RFCOMM/SPP für die serielle Verbindung. Davon getrennt: AVRCP für Medientasten/-steuerung, AVDTP für die Aushandlung, A2DP/RTP für den Medienkanal, SBC für tatsächlich abgegrenzte Codec-Frames. Ein angebotenes Profil oder akzeptiertes `START` beweist keinen Medienverkehr. Die Aufnahme stellt selbst weder A2DP-Sink, AVRCP-Steuerung noch Freisprechprofil bereit. Ob ein Profil **angeboten, verbunden, aktiv, nicht beobachtet oder nicht dekodierbar** war, nur mit dem jeweils passenden Beleg angeben.
- **App-Protokoll:** BCL-INIT, Handshake, Kanalöffnung und Watchdog → Etch-Aufruf/Antwort → SAS-Anmeldung → App-Registrierung (AM), Music-Oberfläche und Modellupdates (RHMI), Fahrzeugdaten (CDS) und AV-Steuerung. Zertifikat-Anfrage, Login-Antwort und kryptografische Verifikation sind verschiedene Aussagen. Für Anfrage/Antwort neben der ID auch Verbindung, Epoche, Kanalpaar und Richtung vergleichen. Öffnet Etch erneut, während BCL-Watchdogs weiterlaufen, ist das keine nachgewiesene Bluetooth-Trennung.
- **HU/UI:** Lokale Eingabe, ausgehende Aktion, Ack, anschließendes Modellupdate und sichtbare Wirkung am Handy separat belegen. Ein lokaler Fokuswechsel ist keine Wire-Aktion; gleiche Uhrzeit oder gleiche Aktions-ID ist keine eindeutige Zuordnung. `unknown`, `lost` oder fehlende Referenzen offen lassen. Erstes auffälliges Paket und Ursache sind nicht dasselbe.

### B3: Kontrollzahlen statt Sollwerte für ein neues Handy

Die Zahlen gelten für den archivierten F20-Lauf `FIELD_B3_GATEB_20261121T112446Z`, nicht für einen aktuellen Simulatorlauf:

- [Duplex-Replay](../tests/iDriveSim.IntegrationTests/BridgeDecoderB3Tests.cs): 22 Relay-Starts, 1 249 Byteabschnitte, 417 174 Bytes Handy→HU und 110 651 Bytes HU→Handy. Von 19 Challenges folgten 18 akzeptierte Logins (10 in Versuch 2, 8 in Versuch 4). Nicht die Summe einer einzigen Sitzung zuschreiben.
- Im Duplex-Replay: sieben Capabilities-Antworten, Feldprofil mit **176 Einträgen / 5 306 Byte**, fünf unterschiedliche App-Registrierungen, Music-Handle 23, 183 `rhmi_setData`, vier `rhmi_onActionEvent` und vier Acks. Die [verdichtete B3-Fixture](../fixtures/b3_gateb_20261121/expected/session.json) zählt aus einem anderen Index 105 `rhmi_setData`; die Zähler sind nicht austauschbar. Spotify war eine Music-Quelle (Modell 444), nicht eine der fünf AM-Registrierungen. Die Aktionen 336 (Music-Einstieg) und 248 (Playlist-Pfad) nicht gleichsetzen.
- [HCI-Replay](../tests/iDriveSim.IntegrationTests/B3MediaTests.cs), jeweils nach `PLAY` auf derselben Relay-Strecke: in den ersten **10 s kein RTP**, in **20 s** handyseitig (`hu131_hci2`) **292 RTP-Pakete** ab +11,691 s, fahrzeugseitig (`phone87_hci1`) **41 RTP-Pakete** ab +10,942 s. Nur fahrzeugseitig sind darin **262 SBC-Frames** belegt (48 kHz, Joint Stereo, 16 Blöcke, 8 Subbänder; 100 mit Bitpool 53). Auf der Handyseite ist der Codec anhand des Payload-Typs nicht bestimmt. Das belegt weder identische weitergeleitete Pakete noch denselben Titel oder hörbare Lautsprecherausgabe.
- **Titelherkunft:** Der Decoder unterscheidet AVRCP-Tasten, Änderungsmeldungen und tatsächliche Textantworten. Eine Track-Änderungsmeldung enthält nicht automatisch einen Titel. Im B3-Mitschnitt sind die dekodierten AVRCP-Textwerte handyseitig leer; der Titel ist dagegen als RHMI-Modellupdate belegt.

## Reale Abnahme – noch offen

Am vorgesehenen Aufbau mit bereits gekoppeltem, autorisiertem Handy gemäß [Handysteuerungs-Testplan](HANDYSTEUERUNG-TESTPLAN.md) durchführen. Keine Demo, kein Feld-Replay, keine Fake-Phone-Verbindung. Für jeden Schritt Run-ID, UTC, Verbindung, Quelle und Paket-/Bytereferenz festhalten.

1. **Aufnahme:** Vor dem Verbindungsversuch starten. Bestanden, wenn der richtige Adapter bestätigt ist, die Brücke tatsächlich RFCOMM als Eingang ausweist und beide Richtungen derselben Verbindung belegt sind. Einen absichtlich ohne Quelle aufgenommenen Vergleichslauf nur als Teillauf werten.
2. **Flackern / Inhalte:** Marker bei Verbindungsbeginn und beim ersten Flackern setzen. Letzten erfolgreichen und ersten fehlenden Schritt je Schicht mit `diagnose.md` vergleichen. Für „Inhalt live“ zwei unterscheidbare Titel A → B → A am Handy wählen; frische Music-Modellupdates und HU-Anzeige müssen folgen. Für „stabil“ die Sitzung zwölf Minuten beobachten und erneut wechseln. Watchdogs allein reichen nicht.
3. **Bedienung / Medien:** Eine belegte auswählbare Zeile markieren, genau einmal drücken. Nur als Rundweg bestanden werten, wenn **eine** passende ausgehende Aktion, Ack, sichtbarer Wechsel **am Handy** und frisches passendes Modellupdate in der HU derselben Sitzung belegt sind. Fehlende Anbindung als solche berichten. Audio separat prüfen: nach `PLAY` mindestens 20 s aufzeichnen; vorhandene RTP-/SBC-Belege zählen. Kein RTP im Ausschnitt ist kein Beweis für Stille. Hörbarkeit nur nach tatsächlicher Beobachtung bestätigen.
4. **Wiederverbinden und abschließen:** Sitzung beenden, neu verbinden, eine Aktion mit vertauschten Titeln wiederholen. Keine alte Antwort der neuen Sitzung zurechnen. Nach Stop Marker und beide Sitzungen in der finalen Timeline prüfen, Lauf-/Quellenstatus, Größe und Hashes kontrollieren. Fehlende Quelle, Drop, Zeitunsicherheit oder nicht unterstützter Decoder begrenzt die Aussage; auch bei `complete` kann eine fachliche Stufe unbewiesen sein.

## Offline-Prüfungen im Repository

Im Solution-Verzeichnis, mit lokal verfügbarem .NET-8-SDK und wiederhergestellten Abhängigkeiten, ohne Real-BT- oder Fake-Phone-Betrieb:

```sh
dotnet test tests/iDriveSim.IntegrationTests -c Release --no-restore --filter "FullyQualifiedName~BluetoothCaptureLifecycleTests|FullyQualifiedName~CaptureJournalTests|FullyQualifiedName~BridgeDecoderTests|FullyQualifiedName~HciRecorderTests|FullyQualifiedName~HciAnalyzer"
dotnet test tests/iDriveSim.IntegrationTests -c Release --no-restore --filter "FullyQualifiedName~BridgeDecoderB3Tests|FullyQualifiedName~B3MediaTests"
dotnet test tests/iDriveSim.Web.Tests -c Release --no-restore --filter FullyQualifiedName~CaptureApiTests
dotnet test tests/iDriveSim.Web.Tests -c Release --no-restore --filter FullyQualifiedName~CaptureWorkflowTests
node --test tests/iDriveSim.Web.Tests/CaptureView.test.mjs
```

Die ersten Tests verwenden lokale Dateien, simulierte Quellen und In-Memory-Verbindungen. Die B3-Tests lesen dagegen echte **archivierte** Bytes aus `esp32.bt-analyzer-main.zip`; ohne auffindbares Archiv werden sie übersprungen (kein Pass-Nachweis). API- und UI-Tests benötigen kein Telefon. Keine dieser Prüfungen ersetzt die reale Abnahme.
