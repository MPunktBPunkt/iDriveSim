# Konzept: Android-Hilfsapp für eine eigene iDrive-App

Stand: 10. Dezember 2026 (Konzept); **Implementierung:** [iDriveLab](https://github.com/MPunktBPunkt/iDriveLab) ab 0.3.x. Fahrzeug im Labor: BMW 118d F20 LCI, NBT Evo. Gegenstelle zum Mitlesen ist iDriveSim. Session-Ablage für Simulator-Tuning: [IDRIVELAB-SESSION-INBOX.md](../IDRIVELAB-SESSION-INBOX.md). Das Thema der späteren App ist offen. Der erste Schritt ist eine Hilfsapp, die anmeldet, registriert, protokolliert und das Menü der Head Unit untersucht.

Die lokale Menü-App aus [PiDrive-Menüs testen](../PIDRIVE-MENU.md) bleibt daneben bestehen. Sie spricht nur das Laborprotokoll `lab.menu` und beweist nicht, dass das Fahrzeug die Seiten annimmt.

## Ziel

Die Hilfsapp soll auf dem OnePlus denselben Bluetooth-Weg benutzen wie AAIdrive:

1. RFCOMM-Kanal 6, BCL, Apache Etch auf Ziel 4004.
2. SAS-Anmeldung, bei der myBMW die Challenge signiert.
3. Ein eigener Name in der Medienliste über `am_registerApp`.
4. Ein Menü, das die Head Unit aus einer RHMI-Beschreibung und `rhmi_setData` zeichnet.
5. Ein Mitschnitt jeder Nachricht, damit iDriveSim und das Fahrzeug dieselbe Sitzung erklären können.

Eine Themen-App kommt erst, wenn dieser Weg auf der echten F20 eine Zeile und eine Liste gezeigt hat.

## Was die Laborläufe schon zeigen

- Bluetooth-Kopplung und SAS sind zwei Schritte. Der Passkey ist nicht die Challenge. Die Head Unit schickt 16 Byte, das Handy antwortet mit einer 512-Byte-Signatur. Erfolg ist die gewöhnliche Void-Antwort auf `sas_login`. Eine gleichnamige Antwort mit `SecurityException` ist eine Ablehnung. Belegt in [F20-SAS-Authentisierung](../F20-SAS-AUTHENTISIERUNG.md).
- Eine bestandene Anmeldung gibt nicht von selbst ein Menü frei. Capabilities, `am_registerApp`, die RHMI-Beschreibung und `rhmi_setData` sind eigene Schritte.
- Der Name in Media/Radio entsteht aus `am_registerApp`. Im Simulator hat das der PiDrive-Lauf vom 21. November gezeigt. Das war ein tcp-fake-Telefon gegen iDriveSim, kein Nachweis am Fahrzeug.
- Ein Menü erscheint in der Vorschau nur, wenn die Beschreibung einen sichtbaren Zustand mit Liste, Beschriftung, Knopf, Häkchen oder Eingabefeld hat und `rhmi_setData` diese Modelle schon gefüllt hat. Ein Bild fällt weg. Ein im XML versteckter Zustand fällt weg. Eine Beschreibung ohne Zeile wird verworfen, und die Vorschau zeigt dann nur **Wiedergabe** und **Zurück**. So verhalten sich in der Sitzung vom 10. Dezember Screen Mirroring, Google, Alexa, Benachrichtigungen und VehicleInformation. Die Karte bleibt sichtbar, weil sie eine gefüllte Liste ist. YouTube und Bluetooth nutzen die gemeinsame Musik-Beschreibung.
- Das APP-Zertifikat im SAS-Bündel nennt freigegebene RHMI-Beschreibungen über Digest. Sechs Zertifikatssätze im Feldmitschnitt B3 sind nicht sechs Menüs. Eine Beschreibung, deren Digest die Head Unit nicht kennt, kann am Fahrzeug abgelehnt werden, obwohl iDriveSim den Upload annimmt.
- Ein Druck auf eine gezeichnete Zeile schickt iDriveSim heute nicht als `rhmi_onActionEvent` zurück. Die Hilfsapp muss auf der echten Head Unit erst messen, ob und mit welchen Argumenten diese Ereignisse ankommen.

## Anmeldung über myBMW

Die Hilfsapp trägt keinen privaten Schlüssel und legt kein Zertifikat in diesem Repository ab. Sie legt das Zertifikatsbündel vor, das der myBMW-Pfad bereits für AAIdrive verwendet, und gibt die Challenge zum Signieren an die auf demselben Telefon installierte myBMW-App. Die Signatur geht als `sas_login` an die Head Unit. Der private Schlüssel verlässt myBMW dabei nicht.

Lehnt myBMW die Anfrage ab oder kommt von der Head Unit eine `SecurityException`, bleibt die Hilfsapp bei diesem Befund stehen und schreibt ihn ins Protokoll. Sie versucht dann keine zweite Anmeldung mit einem eingebetteten Schlüssel.

Außen sieht die Sitzung danach aus wie ein AAIdrive-Kanal: `sas_certificate`, Challenge, `sas_login`, danach `rhmi_getCapabilities`. Welcher Android-Prozess signiert hat, steht in diesen Paketen nicht.

## Zwei Gegenstellen

| Gegenstelle | Anmeldung | Eigenes Menü |
|---|---|---|
| iDriveSim | Dieselbe SAS-Folge, im Labor bereits mit AAIdrive. | Eine sichtbare Liste mit `rhmi_setData` wird gezeichnet. Der Upload einer unbekannten Beschreibung ist hier der normale Weg. |
| F20 im Fahrzeug | Derselbe myBMW-Pfad ist für AAIdrive belegt, für eine neue App noch nicht. | Erst `rhmi_checkResource` zeigt, ob die Beschreibung erlaubt ist, hochgeladen werden muss oder abgelehnt wird. |

Die Hilfsapp spricht beide. Ein grünes Menü in der Vorschau gilt erst am Fahrzeug als belegt, wenn dieselbe Beschreibung dort angenommen wurde und die Zeile in Media/Radio steht.

## Erste Fassung der Hilfsapp

Die App hat noch keinen Produktnamen. In der Medienliste heißt sie vorerst so, dass der Name und der Menütitel ein gemeinsames Wort von mindestens vier Buchstaben tragen. Sonst öffnet die Vorschau die lokale Hülle statt der übertragenen Liste.

Sie baut eine Sitzung auf und hält sie, solange der BCL-Watchdog auf Ziel 5001 läuft. Den SPP-Kanal belegt eine Verbindung. AAIdrive und die Hilfsapp können ihn nicht gleichzeitig führen. Das Protokoll nennt, welche der beiden verbunden war.

Nach der Anmeldung fragt sie die Capabilities ab und zeichnet die Antwort auf. Die 176 RHMI-Merkmale und die davon getrennten CDS-Fahrzeugwerte stehen in [Capabilities und Fahrzeugdaten](capabilities.md). Fahrzeugdaten liest sie nur mit, wenn die Head Unit sie von sich aus anbietet. Sie schreibt keine CDS-Werte und löst keine Fahrzeugfunktion aus.

Dann registriert sie genau eine App:

- `am_create`
- `am_addAppEventHandler`
- `am_registerApp` mit Name, Paket und Kategorie

Für das Menü prüft sie zwei Beschreibungen und lädt nur die, welche die Head Unit nicht schon hat:

1. Die bekannte Musik-Beschreibung, Digest `e9e31c31110680e13b7a112a7d77eb55`. Sie ist der bisher belastbare Träger für Zeilen, weil die Vorschau und AAIdrive sie bereits benutzen.
2. Eine kleine eigene Beschreibung: ein sichtbarer `hmiState`, ein Textmodell für den Titel, eine Liste für die Zeilen. Kein Bild, kein versteckter Folgezustand.

In die angenommene Beschreibung schreibt sie wenige feste Zeilen, zum Beispiel den Namen der Hilfsapp und einen Zeitstempel der Sitzung. Weitere Zustände füllt sie erst, wenn die Head Unit sie fokussiert. So ist im Mitschnitt zu sehen, ob ein Fokusereignis ankommt und welche Modellnummern die Head Unit dabei nennt.

Jeder Etch-Aufruf landet in einem Protokoll auf dem Telefon: Richtung, Typ, Handle, Modell, Text, Bytezahl und ob die Nutzlast ein PNG oder JPEG enthält. Dazu die drei Antworten, die über das Menü entscheiden: `rhmi_checkResource`, `rhmi_setResource` und `am_registerApp`. Das Protokoll bleibt auf dem Gerät. Zertifikate, Signaturen und Rohschlüssel werden nicht in dieses Repository kopiert.

## Fragen, die diese Fassung beantworten soll

- Nimmt die F20 die Anmeldung an, wenn myBMW für diese App signiert?
- Steht der registrierte Name danach in Media/Radio, im Fahrzeug und in iDriveSim?
- Antwortet `rhmi_checkResource` für die Musik-Beschreibung mit Treffer und für die eigene Liste mit Upload, Treffer oder Ablehnung?
- Welche `rhmi_onHmiEvent`- und `rhmi_onActionEvent`-Nachrichten schickt die Head Unit, wenn die Liste geöffnet und eine Zeile gedrückt wird?
- Reichen die Modelle der Musik-Beschreibung für ein eigenes Menü, falls die eigene Beschreibung am Fahrzeug abgelehnt wird?

Erst die Antworten darauf legen fest, ob die Themen-App eine eigene Liste bekommt oder ihre Zeilen in die schon erlaubte Musik-Beschreibung schreiben muss.

## Themen-App danach

Sie verwendet dieselbe Anmeldung und dieselbe Registrierung. Ihr Menü bleibt eine sichtbare Liste, deren Titel den registrierten Namen enthält. Zeilen und Folgeseiten kommen aus dem, was die Hilfsapp auf der F20 wirklich empfangen und bestätigt hat. Aktionen gibt es nur für Ereignisse, deren Form der Mitschnitt gezeigt hat.

Bildschirme, Assistenten und Videobilder sind damit nicht eingeschlossen. Dafür hat der Lauf vom 10. Dezember Statussätze geliefert und keine Bildrahmen.

## Abgrenzung

- Kein zweites PiDrive über `lab.menu`. Das bleibt der schnelle Test ohne Bluetooth.
- Kein Ersatz für AAIdrive und kein Mitlesen einer fremden Sitzung. Die Hilfsapp öffnet ihre eigene Verbindung.
- Keine Schlüssel, Zertifikate oder Signaturen in `docs/`, `fixtures/` oder im Quellbaum.
