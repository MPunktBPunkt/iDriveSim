# Laborbericht — zwei Bluetooth-Mitschnitte, 10. Dezember 2026

**Handy:** OnePlus 12, AAIdrive. **Adapter:** `hci1` `00:1A:7D:DA:71:02`, RFCOMM-Kanal 6.  
**Rohdaten** bleiben lokal unter `/home/martin/idrivesim-captures/` und sind nicht Teil dieses Commits. Beide Läufe sind `complete`, `dropped=0`, `finalized=true`. Die Assembly-Zeichenkette beider Manifeste ist noch `1.0.0+4fe0670`, weil der laufende Stand beim Mitschnitt nicht committet war.

Zeiten unten sind CET (UTC+1). Die Dateien selbst sind in UTC sortiert. Der BlueZ-Host lag beim Start 78–86 ms vor der .NET-Uhr, mit einer Handshake-Spanne von etwa ±80 ms. Warteschlangenlatenz und spätere Drift sind nicht gemessen.

| Lauf | CET | Ereignisse | HCI-Records | Handy → HU | HU → Handy |
|---|---|---:|---:|---:|---:|
| `1fa8b0c7…` Audible-Neuaufbau | 11:22:48–11:23:34 | 18 133 | 4 174 | 576 396 B | 93 349 B |
| `d4918fa5…` Screen Mirroring | 11:36:34–11:42:31 | 30 693 | 6 930 | 753 287 B | 154 461 B |

Der erste Lauf beginnt nach einem ACL-Abbau und sieht den kompletten Neuaufbau. Der zweite beginnt vor dem erneuten Verbinden und läuft über die Bildschirmfreigabe am Handy bis zum Stopp.

## Was tatsächlich aufgezeichnet ist

Das Journal der Web-HU bleibt eine Ereignisliste und ist nicht die Aufnahme. Die Aufnahme schreibt drei Dinge:

- HCI-Monitor des Adapters (`raw/adapter.btsnoop`), passiv, vor dem Speichern auf `hci1` gefiltert.
- Den SPP-Strom beider Richtungen nach der Brücke (`*.phone-to-hu.bin`, `*.hu-to-phone.bin`). Dort liegen BCL und Etch, einschließlich der Ressourcen-Bytes.
- `events.jsonl`, die dekodierten Ereignisse. `diagnose.md` nennt den letzten Beleg je Schicht. Zertifikat und Signatur stehen dort nicht im Klartext. Die Rohdateien enthalten sie.

Beide Läufe haben eine BCL-Epoche, keinen Abbruch der seriellen Pipe und einen BCL-Watchdog in beiden Richtungen (erster Lauf 18+18 Frames, Abstand etwa 2,2 s; zweiter Lauf 126+126 Frames, Abstand etwa 2,5 s). Die lokale SAS-Prüfung ist `valid`. Es gibt zwölf `sas_certificate` je Lauf, auf den einzelnen Etch-Kanälen, nicht als eine Anmeldung.

Im dekodierten HCI des ersten Laufs fehlen RTP und SBC. AVRCP (22), AVDTP (22) und ein A2DP-Medienkanal (2 Pakete, Öffnung, kein Medienstrom) sind belegt. `avdtp_open` ist da, `avdtp_start` nicht. Im zweiten Lauf fehlen AVRCP, AVDTP, A2DP, RTP und SBC vollständig. Ein `hci_connection_complete` ist dort ebenfalls nicht dekodiert. `Connected=yes` kommt nur aus der BlueZ-Abfrage um 11:36:52. 351 HCI-Records dieses Laufs sind `unknown-or-incomplete` (erster Lauf: 13). Das ist eine Decoderlücke, kein Beweis, dass die Pakete gefehlt haben. Kernel-Drops ohne Meldung bleiben ungezählt.

## Eine AAIdrive-Sitzung ist viele Etch-Kanäle

Direkt nach dem Handshake entstehen dieselben RHMI-Apps, in beiden Läufen, jeweils mit eigenem Kanal und anschließendem `rhmi_setResource` oder Cache-Treffer:

| App-Id auf dem Draht | Rolle |
|---|---|
| `me.hufman.androidautoidrive.music` | Now Playing, Playlist, Cover |
| `me.hufman.androidautoidrive` | Basis-App |
| `me.hufman.androidautoidrive.mapview` | Karte, Zoomliste |
| `me.hufman.androidautoidrive.calendar` | Kalender |
| `me.hufman.androidautoidrive.notification.readout` | Vorlese-App |
| `me.hufman.androidautoidrive.notification.statusbar` | Statusleiste |
| `io.bimmergestalt.idriveconnectaddons.screenmirror` | Screen Mirroring, eigener Kanal |

Je Lauf 17 `rhmi_checkResource` und 6 `rhmi_setResource`. Die Uploads sind abgeschlossen (`_result_rhmi_setResource`). Die größten sind 85 652, 84 650, 54 705, 14 007 und 13 662 Byte. Ein 85-KiB-Upload auf RFCOMM ist in diesen beiden Läufen durchgekommen. Die Musik-DESCRIPTION ist darunter nicht als eigener großer Upload zu sehen. Sie bleibt der bekannte Cache-Treffer.

`am_registerApp` kommt danach, und mehrere Apps teilen sich einen AM-Client:

- Screen Mirroring hat einen eigenen AM-Kanal (Kanal 13, Handle 12) und die App-Id `io.bimmergestalt.idriveconnectaddons.screenmirror`.
- Google und Amazon Alexa teilen sich Kanal 15, Handle 13.
- Bluetooth, YouTube und im ersten Lauf auch Audible teilen sich den AM-Client des Musikkanals, Handle 24.
- Benachrichtigungen und VehicleInformation haben eigene Kanäle.

Das Ereignisfeld `package` ist in allen 16 bzw. 17 Registrierungen leer. Die Kennung steht trotzdem im Rohpaket, als Etch-String mit Tiny-Länge. Für Screen Mirroring sind App-Id und `ident` derselbe 49-Byte-Text. Die Länge ist das einzelne Byte `0x31`, nicht ein getaggtes BYTE. Der bisherige Leser hat Tiny-Ints nur bis 31 erkannt und die Kennung verworfen. Deshalb blieb die App in der Oberfläche sichtbar, und `AM_APP_START` ging nicht hinaus. Meldung im Journal des ersten Laufs, 11:23:08, nach dem Druck auf Audible: `AM app start app.audible not sent`. Im HU-Rohstrom dieses Laufs gibt es kein `AM_APP_START`.

Dieselbe Grenze trifft jede App-Id über 31 Byte, also auch YouTube (`androidautoidrive.com.google.android.youtube`). Der zweite Lauf ist mit dem korrigierten Leser gefahren. Im HU→Handy-Rohstrom liegen zwei `AM_APP_START` für `io.bimmergestalt.idriveconnectaddons.screenmirror` (11:37:24 und 11:37:43). Der Capture-Decoder hat daraus kein benanntes `am_onAppEvent` gemacht. Die Bytes sind nur im Rohfile und im Prozessjournal belegt.

## Audible hat kein eigenes Menü

Audible registriert sich nur als AM-Zeile, Kategorie Multimedia, ohne `rhmi_create`. Ein Innenmenü wird nicht hochgeladen. Was läuft, schreibt die Musik-App in die bekannten Modelle:

| Modell | Rolle im ersten Lauf | Wert |
|---|---|---|
| 445 | Künstler, 57 Updates | durchgehend `Kapitel 32` |
| 446 | Album, 57 Updates | `Hildegard Rudolph` |
| 447 | Titel | Lauftext durch `ganz leicht: Der neue Hörkurs` |
| 456 | Cover | ein Bild, 16 925 Byte |
| 458 | Playlist | drei Zeilen, ebenfalls der Lauftext plus Zurück / Nächster |
| 451, 452, 462 | Zeiten und Fortschritt | laufen mit |

Der Titel ist kein fester String. Er wandert zeichenweise durch den Hörkursnamen (`ganz leicht…`, `z leicht…`, `eicht…`, `ht…`, leer, von vorn). Ein einzelner Blick zeigt deshalb ein abgeschnittenes Wort, obwohl derselbe Titel durchläuft. Der Druck auf die Audible-Zeile im ersten Lauf hat das Handy nicht umgeschaltet. Die Metadaten liefen schon vorher auf der Musik-App.

Im zweiten Lauf erscheint Audible erst um 11:40:50, drei Minuten nach den anderen Apps, wieder nur als AM-Zeile auf dem Musik-Client. Ab dann sind Künstler und Titel Leerzeichen. Ein Cover von 66 496 Byte (ein PNG 320×320 im späteren Strom) kommt um 11:40:51 auf Modell 456. Eine Audible-DESCRIPTION gibt es auch hier nicht.

## Screen Mirroring schickt den Status, dann keine Bilder

Die Mirror-App ist ein eigenes RHMI-Programm auf Kanal 13. Sie lädt 85 652 Byte hoch und setzt danach kleine `rhmi_setData` (84 Byte) auf die Modelle 474, 475, 476, 483, 484, 485, 494 und 496. Lesbare Zustände gibt es genau zwei, beide um 11:37:43:

- `Screen mirroring not ready`
- `Grant mirroring permission`

Im selben Augenblick kommt `rhmi_triggerEvent` mit `eventId=6` und eine zweite `am_registerApp` derselben App. Ein unbenanntes Etch-Paket von 169 Byte (`type=40157b49`) liegt auf demselben Kanal. Nach 11:37:43 hat Kanal 13 kein weiteres Bild und kein weiteres `setData` über 200 Byte. Die Freigabe des Bildschirms am Handy, nach 11:38, hat auf diesem SPP-Strom keinen Bildrahmen erzeugt.

Die 210 PNG-Signaturen im zweiten Handy→HU-Strom sind keine Bildschirmfotos. Sieben liegen im Aufbau (überwiegend 48×48, die App-Icons). Danach kommen 200 Bilder à 65×51 Pixel und 354 Byte, passend zur Zahl der Playlist-Updates auf Modell 458, plus das eine Cover 320×320. JPEG kommt in keinem der beiden Ströme vor (`FF D8 FF` = 0).

## Fahrzeugdaten

Beide Läufe abonnieren dieselben CDS-Eigenschaften, jeweils als Anfrage und Ereignis. Darunter `vehicle.language`, `vehicle.country`, `vehicle.VIN`, `navigation.GPSPosition`, `navigation.GPSExtendedInfo`, `navigation.guidanceStatus`, `navigation.currentPositionDetailedInfo`, dazu Motor, Fenster, Hybrid-SOC und `hmi.graphicalContext`. Der Mitschnitt belegt die Abos, nicht den Inhalt der Antworten. Die bekannte Platzhalter-Antwort für eine unbekannte Navigationseigenschaft ist damit nicht widerlegt.

## Folgerungen

- Eine neue SPP-Sitzung bringt die AM-Liste in wenigen Sekunden. Audible kann Minuten später nachziehen und bleibt eine Zeile ohne Layout. Hörbuch-Metadaten sind die Musik-Modelle, mit Lauftext im Titel.
- `AM_APP_START` braucht Handle, `ident` und App-Id desselben AM-Clients. App-Ids über 31 Byte sind auf dem Draht ein Tiny-Int. Ohne diesen Leser öffnet das Auto die App nicht, und das Handy bleibt bei „open the app in the car“.
- Screen Mirroring hat Layout, Statuszeilen und einen Trigger. Einen Bildstrom über Etch/SPP hat die Freigabe am Handy in diesem Fenster nicht ausgelöst. Ein Spiegelbild muss als größere `rhmi_setData` auf Kanal 13 gesucht werden. Die kleinen PNGs der Playlist sind es nicht.
- A2DP wird auf diesem Adapter verhandelt (erster Lauf) und in einem kurzen Fenster auch wieder gar nicht (zweiter Lauf). Medientakte, RTP und SBC fehlen in beiden Dekodierungen. Hörbarkeit ist damit nicht belegt.
- Der Capture-Decoder benennt ausgehendes `am_onAppEvent` nicht und lässt `package` leer, obwohl die App-Id im Rohpaket steht. Für den nächsten Mirror-Versuch ist der Rohstrom der HU-Richtung die Stelle, an der der Start und eine folgende Bildnutzlast zu sehen wären.
