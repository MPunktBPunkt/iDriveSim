# Handysteuerung mit iDriveSim und dem OnePlus nachweisen

**Stand: 09.12.2026. Ziel:** In der HU-Vorschau eine vom Handy gelieferte Musikzeile auswählen, einmal drücken und die Wirkung **am OnePlus und im zurückgelieferten Menü** sehen. Der Test betrifft die von AAIdrive angebotenen Funktionen, nicht die Fernsteuerung beliebiger Android-Oberflächen. Ein grünes Verbindungssymbol, eine lokale Fokusänderung oder ein nachgebauter Spotify-Bildschirm sind dafür kein Nachweis.

## Erstkopplung oder Wiederverbinden?

Bei einem **neuen Handy** endet der HU-Menüpunkt „Mobile Geräte verwalten → Neues Gerät verbinden“ heute mit einem Hinweis; OK kehrt zur Geräteliste zurück. Der Simulator öffnet kein zeitbegrenztes Kopplungsfenster, zeigt keinen Passkey und liest die Liste „Bekannte Geräte“ nicht aus den gespeicherten Bluetooth-Kopplungen. Das vorgegebene „OnePlus 12“ in dieser Liste beweist also keine Kopplung.

Bis dieser Ablauf integriert ist, die Erstkopplung über die Bluetooth-Verwaltung des **BlueZ-Hosts am vorgesehenen Adapter** durchführen: Gerät sichtbar machen, am Handy auswählen, angezeigte Zahlen vergleichen und bei Übereinstimmung auf beiden Seiten bestätigen. Bei bereits gekoppeltem Handy entfällt dieser Schritt. Für die Wiederverbindung laufen Web-HU und Bluetooth-Brücke ohne KI-Assistenten; im Real-BT-Modus lauscht die Web-HU beim Start auch auf vom Handy eröffnete Sitzungen.

**Debug → Bluetooth · Kopplung und Verbindung** zeigt den letzten HU-Menüversuch: Hinweis bei „Neues Gerät“, bei bekannten Geräten die vom Backend gemeldeten Verbindungsschritte und Abschluss, Fehler oder Abbruch. Labor-TCP und reine Simulation sind entsprechend beschriftet. Eine ausschließlich vom Handy gestartete App-Sitzung erscheint unter Transport/Session. Keine dieser Anzeigen bestätigt einen Passkey. Für die spätere Integration wäre der getrennte Abnahmetest: Ungekoppeltes Handy sieht die HU nur im Kopplungsfenster → identischer Code auf beiden Anzeigen → beidseitige Zustimmung → BlueZ meldet das Gerät gekoppelt → Gerät bleibt nach Neustart in der Liste. Bei Ablehnung oder Zeitablauf darf kein neuer Eintrag entstehen.

## Das bekannte Verbindungsflackern

**Grün ↔ grau alle 2–5 Sekunden:** Der [Laborbericht vom 21.11.](lab-results-2026-11-21-csr-observe.md) und [NEXT_TESTS, Punkt 11c](NEXT_TESTS.md) beschreiben eine Anmeldeschleife **oberhalb der Bluetooth-Verbindung**. Nach erfolgreicher Anmeldung lieferte der Simulator auf `rhmi_getCapabilities` nur das kleine Laborprofil (12 Einträge, ca. 315 Byte). Darauf schloss das Handy den Etch-Kanal, öffnete ihn erneut und meldete sich wieder an. Die äußere BCL-Verbindung blieb aktiv: [291 zusätzliche Watchdog-Antworten in zwölf Minuten, kein EOF](lab/csr7102-soak12m-20261121.json). App-Registrierungen und `setData` blieben bei null. Neu koppeln adressiert dieses Fehlerbild nicht.

**Was inzwischen korrigiert ist:** Die Web-Bluetooth-Sitzung wählt heute das [Feldprofil B3](FIELD-CAPS.md) mit 176 Einträgen (Feldantwort ca. 5306 Byte). Ein Diagnose-Detail: Kann die Feldtabelle nicht geladen werden, fällt [die Auflösung im Code](../src/iDriveSim.Bcl/Etch/EtchSasStub.cs) auf die kleine Tabelle zurück. Der angeforderte Profilname allein beweist also nicht, welche Tabelle gesendet wurde. Zur Unterscheidung die **tatsächliche Eintragszahl** der Antwort verwenden. Der lokal bestandene Profiltest prüft eine große Antwort; er sagt nichts über den auf dem Laborhost laufenden Build.

**Davon zu trennen:** Im [OnePlus-Lauf mit Feldprofil](lab-results-20261121-oneplus-realbt.md) wurde BCL kurz aktiv (138 Frames), danach meldete die Brücke `pipe_closed`; weiterhin keine App-Registrierung und kein `setData`. Das ist nicht derselbe Befund wie eine Etch-Neuanmeldung bei ununterbrochenem Transport. Die [heutige Brücke](../scripts/bt_host_rfcomm_bridge.py) hält die TCP-Seite bei einem kurzen Abbruch des seriellen Bluetooth-Kanals (RFCOMM) offen, damit der Simulator dem Handy beim Wiederöffnen nicht zuvorkommt. **Warum der spätere Lauf abbrach und ob das aktuelle OnePlus-Setup stabil ist, ist damit nicht bewiesen.**

## 1. Einen Live-Lauf ohne Demo aufzeichnen

Die [Bluetooth-Aufzeichnung im Debug-Tab](BLUETOOTH-CAPTURE.md) vor dem Verbindungsversuch starten. Sie hält Controller-Pakete, Bridge-Ereignisse und Bedienmarker im selben Lauf fest.

Den [Handy-Prüfablauf](PHONE-MENU.md) mit der vorhandenen Brücke und dem gekoppelten OnePlus verwenden. Web-HU im Real-BT-Modus, kein Fake-Phone, kein `b3-demo`, keine statische AAIdrive-Umschaltung. Vor dem Verbinden Zeitpunkt, laufenden Build, Brückenversion und in AAIdrive aktivierte Apps notieren. **Audible war bei B3 nicht aktiviert**; sein Fehlen ist dort kein Fehler.

Ab Verbindungsbeginn die Ausgaben von Brücke und Web-Host zeitlich mit `/api/state` (`media.phoneSession`) und `/api/diagnostics` abgleichen. `piping` muss den seriellen Bluetooth-Eingang zeigen; `realBt=true` allein reicht nicht. Beim Flackern den **ersten** der folgenden Unterschiede zum erfolgreichen F20-Lauf festhalten:

- **Etch schließt/öffnet sich wiederholt, während BCL weiter antwortet:** Effektive Profilgröße und letzte Anfrage/Antwort vor dem ersten Schließen prüfen. `capabilitiesReplies` zählt Antworten, **nicht** deren Einträge. Fehlt im Web-Lauf die Eintragszahl, dafür Laufzeitdiagnose ergänzen oder einen separaten Diagnose-Lauf protokollieren; zwei Listener dürfen nicht gleichzeitig dieselbe Brücke belegen.
- **`pipe_closed` bzw. `rfcomm_flap_rearm` kommt zuerst:** Zeitpunkt des RFCOMM-Endes, Fortbestand der TCP-Verbindung und Beginn der nächsten BCL-Sitzung vergleichen. `pipe_closed` allein verrät nicht, welche Seite zuerst geschlossen hat. Ein `phone-menu-idle` nach 60 Sekunden ist lediglich das Leeren der Anzeige.
- **Transport und Anmeldung bleiben bestehen, aber der Inhalt fehlt:** Mit der [F20-Referenz](../fixtures/b3_gateb_20261121/rhmi/semantic_trace.jsonl) getrennt vergleichen: App-Registrierung → `apps`; Music-Erzeugung/Initialisierung → `musicHandle` → `setDataCalls` → `musicUpdates`. Fehlt schon die Nachricht vom Handy, hilft eine UI-Änderung nicht. Kommt sie an, aber `musicUpdates` oder die Anzeige bleiben unverändert, Decoder bzw. Projektion prüfen.

## 2. Zuerst Handy → HU beweisen

In Spotify am OnePlus zwei klar unterscheidbare Titel **A → B → A** wählen. Für jeden Wechsel Uhrzeit, Titel am Handy, `sessionId`, `musicUpdates`, empfangenen Titel und `/api/screens/current` festhalten. **Bestanden:** Die HU folgt beiden Wechseln mit den richtigen Werten; währenddessen keine Anmeldeschleife und kein unbemerkter Sitzungswechsel. Anschließend für den Vergleich mit dem historischen Flackern die Verbindung über ein zwölfminütiges Beobachtungsfenster halten und am Ende noch einmal wechseln. Watchdog-Antworten allein zählen nicht.

Quellen getrennt beurteilen: Für aktiviertes YouTube oder Screen Mirroring den empfangenen App-Namen mit der Zeile unter Media/Radio vergleichen. Spotify war bei B3 eine Musikquelle, keine eigene App-Registrierung. Für das jetzt aktivierte Audible offen protokollieren, **ob** ein App-Eintrag, ein Quellenwechsel in Modell 444 oder beides ankommt. Eine Registrierung belegt noch nicht die Bedienbarkeit der App.

## 3. Genau eine Bedienaktion anbinden und testen

**Noch zu implementieren:** Der lokale PiDrive-WebSocket bedient die separate Labor-App. Bei einer Handy-Liste bewegt die HU den Fokus lokal; durch Drücken wird heute keine entsprechende Auswahl ans OnePlus gesendet.

1. Eine vom Handy gelieferte Liste mit zwei unterscheidbaren, auswählbaren Zeilen verwenden. Aus der zur Ansicht passenden Oberflächenbeschreibung bzw. einem beobachteten Bedienvorgang die Bindung **Komponente + Aktion + ausgewählte Zeile** belegen. Modell 458 liefert Listeninhalt, keine universelle OK-Aktion. Die [Feldaktionen 336 und 248](F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md) gehören zu verschiedenen Bedienpfaden. Ist die Bindung für die gewählte Liste offen, zuerst genau diese Auswahl an der Original-HU aufzeichnen und vergleichen.
2. Die Eingabe über die bestehende aktive App-Sitzung zustellen. Sitzungs-ID, aktuelles App-Handle, Zeilenbezug und genau eine ausgehende Aktion pro Druck korrelieren. Eine Bestätigung und das nachfolgende Modellupdate getrennt erfassen. Bei Timeout nicht blind erneut senden; eine verspätete Antwort aus der alten Sitzung darf die neue Ansicht nicht ändern.
3. **Automatisierter Test vor dem Hardwarelauf:** Eine simulierte Gegenstelle liefert zwei Zeilen. Nur drehen → kein Auswahlbefehl. Einmal drücken → genau ein Befehl für die zweite Zeile. Erst die Antwortdaten verändern den dargestellten Inhalt. Zusätzlich fehlende Bestätigung, deaktivierte/veraltete Zeile sowie Trennung zwischen Druck und Antwort prüfen. Diese Tests sind geplant, nicht schon durch den PiDrive-Test abgedeckt.
4. **Live-Abnahme:** Am OnePlus läuft Titel A. Ohne das Handy zu berühren in iDriveSim Titel B wählen und einmal drücken. **Bestanden:** Genau eine ausgehende Auswahl, passende Bestätigung, B am Handy und ein frisches, zu B passendes Modellupdate auf der HU. Weder eine Bestätigung ohne Wirkung noch ein automatischer Titelwechsel reicht. Nach Trennen und Wiederverbinden in der neuen Sitzung mit vertauschten Titeln wiederholen.

## Ergebnis festhalten

Pro Lauf eine Zeile: `Build | UTC | Sitzung / Eingang | effektives Profil | letzter erfolgreicher Schritt | Bedienung | Antwort | Handy vorher/nachher | HU vorher/nachher | erster Fehler`. Live, Feld-Replay und synthetischen Test ausdrücklich unterscheiden. Erfolgsstufen separat berichten: **Verbindung stabil**, **Handy-Inhalt live**, **Bedienung hin und zurück**, **Wiederverbindung**.

**Offline-Stand bei Planerstellung:** Der vorhandene Feldprofiltest (1 Fall) und `PhoneMenuProjectionTests` (5 Fälle) bestanden mit dem Release-Build. Sie prüfen Profil und Anzeige, nicht eine neue OnePlus-Verbindung. Wiederholen aus dem Verzeichnis der Solution:

```shell
dotnet test tests/iDriveSim.Bcl.Tests -c Release --filter FullyQualifiedName~Default_stub_serves_Field_B3_capabilities_map
dotnet test tests/iDriveSim.IntegrationTests -c Release --filter FullyQualifiedName~PhoneMenuProjectionTests
```
