# iDrive: Ergänzungen zur Facts Collection

Abgleich vom 09.12.2026 mit [iDrive Facts collection.txt](iDrive%20Facts%20collection.txt). „Neu“ heißt hier: **in der Sammlung nicht enthalten oder dort noch als offen geführt**. Die Aussagen gelten für den untersuchten BMW F20 mit NBT-Evo-Head-Unit (HU). Ergebnisse aus iDriveSim sind gesondert als Laborbefunde gekennzeichnet.

`B3/` bezeichnet im [Analyzer-Archiv](../esp32.bt-analyzer-main.zip) den Feldmitschnitt `esp32.bt-analyzer-main/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/`. Der [Verbindungsbericht](F20-HANDY-HU-VERBINDUNG-FACTS.md) enthält den vollständigen Ablauf und die Byteoffsets; hier stehen nur die Ergänzungen.

## 1. Nach `PLAY` gab es im selben Feldlauf Audiopakete

**Korrektur zu C4/C4b und C-BT53:** Für den seriellen Etch-Strom bleibt „kein Audio nachgewiesen“ richtig. Die beiden gleichzeitig aufgezeichneten Bluetooth-Controller-Mitschnitte enthalten aber einen **separaten Medienkanal**. Die vollständige 74-Byte-`PLAY`-Nachricht lässt sich in beiden Mitschnitten genau einmal identifizieren. Die Kanalöffnung und der bestätigte AVDTP-`START` allein waren nicht der Beweis; danach folgten tatsächlich Medienpakete.

| Beobachtung am 21.11.2026 (UTC) | Handy → Relay (`hu131_hci2`) | Relay → F20 (`phone87_hci1`) |
|---|---:|---:|
| `PLAY` auf dieser Strecke | 11:35:54,556659 | 11:35:54,762177 |
| Erstes nachfolgendes Medienpaket | 11:36:06,247897 | 11:36:05,703750 |
| Abstand zum lokalen `PLAY` | +11,691 s | +10,942 s |
| RTP-Medienpakete in den ersten 10 s | 0 | 0 |
| RTP-Medienpakete in den ersten 20 s | 292 | 41 |
| Davon vor Ende des erfolgreichen Relay-Laufs | 251 | 33 |

Die **41 fahrzeugseitigen RTP-Pakete** enthalten **262 vollständig abgrenzbare SBC-Audioframes**: 48 kHz, Joint Stereo, 16 Blöcke, 8 Subbänder. Anders als bei der in C-BT5 dokumentierten *Codec-Aushandlung* wurde hier die tatsächliche Nutzlast ausgewertet. Der Bitpool war **nicht konstant 53**: elf Werte zwischen 23 und 53, davon 100 Frames mit Bitpool 53. Pro RTP-Paket lagen fünf bis elf SBC-Frames vor; ihre berechneten Längen verbrauchen jeweils die gesamte SBC-Nutzlast.

**Beweisgrenze:** Auf der Handyseite belegt RTP auf dem ausgehandelten Medienkanal den Transport; der dynamische Payload-Typ 127 allein identifiziert keinen Codec. Das erste fahrzeugseitige Paket erschien sogar vor dem ersten nachfolgenden handyseitigen Paket. Die Messung belegt daher weder die unmittelbare Weiterleitung desselben Pakets noch denselben Musiktitel auf beiden Strecken. Hörbare Lautsprecherausgabe bleibt unbelegt. Ein Abbruch der Messung zehn Sekunden nach `PLAY` hätte hier fälschlich „keine Medienpakete“ ergeben.

*Primärbeleg:* `B3/btmon/hu131_hci2.btsnoop` und `B3/btmon/phone87_hci1.btsnoop`; Zeitanker `B3/raw/phone_to_hu.bin`, `P@0x315a6`. Die Dateinamen nennen die **Adapterrolle**: `phone87` ist der Mitschnitt **zum Fahrzeug**, `hu131` der **zum Handy**.

## 2. SAS: 18 Feldsignaturen geprüft; die Nachrichten-ID allein genügt nicht

**Korrektur zu „Offline RSA-VERIFY dieses Field-Captures = noch OPEN“:** Die acht in C-D34 genannten Prüfungen waren Labordaten. Für **B3 am echten F20** liegen zusätzlich 18 verschiedene verwendete Challenges, 18 verschiedene Signaturen und 18 positive HU-Antworten vor. Die verwendeten Challenges und Signaturblöcke finden sich jeweils genau einmal im zugehörigen Rohstrom. Die Offline-Prüfung mit dem öffentlichen Schlüssel des mitgeschnittenen App-Zertifikats ergab **18/18 gültig**; bei einem geänderten Digest-Bit schlug sie **18/18-mal** fehl.

- Die 18 Login-Aufrufe haben nur **16 unterschiedliche Etch-Nachrichten-IDs**. Zwei IDs wurden je zweimal verwendet, auf den logischen Clients **14/15** bzw. **15/16**. Die Antwort-ID allein lässt deshalb bei **vier** Aufrufen je zwei Zuordnungen zu. Mit Relay-Lauf, BCL-Kanalpaar und Antwort-ID sind **alle 18** eindeutig.
- Die HU lieferte insgesamt **19** Challenges. Für die zusätzliche Challenge bei `H@0x1afc8` im zweiten datenführenden Lauf ist kein Login zugeordnet. Sie ist **kein** beobachteter Authentisierungsfehler.

*Belege:* `B3/forensic/SAS_CRYPTO_VERIFY.json`, `B3/forensic/ETCH_TIMELINE.json` und die beiden Richtungen unter `B3/raw/`; [SAS-Feldaudit](../technology-audit-main/technology-audit-main/audits/bmw-sas-auth-field-crypto-2026-11-21/README.md). Der Nachweis betrifft die autorisierte Handy-App, nicht einen unabhängigen Standalone-Client.

## 3. Nur zwei von 22 Relay-Starts trugen einen App-Dialog

`B3/b3.jsonl` protokolliert **22 Starts, aber nur 21 Endmeldungen**. Die richtungsweise Summe der Byte-Ereignisse ab jedem Start stimmt mit beiden Rohdateilängen exakt überein. So lassen sich die 18 Anmeldungen und das Menü dem richtigen Versuch zuordnen:

| Versuch, ab 1 gezählt | Handy → HU / HU → Handy | Was in diesem Versuch belegt ist |
|---|---:|---|
| Nr. 2 · 62,368 s | 349.213 / 87.266 Bytes | **10** bestätigte Logins; fünf App-Registrierungen, fünf initialisierte Oberflächen, sichtbare Musikansicht und `PLAY`. |
| Nr. 4 · 34,240 s | 66.841 / 23.385 Bytes | **8** bestätigte Logins bei neun Challenges. Der Methodenindex enthält drei Capabilities-Abfragen und drei `rhmi_create`, aber keine zweite vollständige Menüinitialisierung. |
| Übrige 20 Starts | jeweils 56 / 0 Bytes | Kein HU-Nutzdatenrückweg im Relay-Protokoll. Das sind keine 20 SAS-Ablehnungen. |

*Belege:* `B3/b3.jsonl`, `B3/raw/{phone_to_hu,hu_to_phone}.bin`, `B3/forensic/ETCH_TIMELINE.json`. Einen vollständigen Lauf mit **18 Anmeldungen und einer einzigen Menüinitialisierung** aus den Gesamtzählern abzuleiten wäre falsch.

## 4. Welche Musikmodelle die echte HU tatsächlich benutzte

**C11 und C-BT52 widersprechen einander:** C11 nennt die Music-DESCRIPTION „OPEN Extraktion“, C-BT52 nennt Datei und Feldabgleich bereits „CLOSED“. Die XML-Datei selbst ist also **kein** neuer Fund für die Sammlung. Was fehlt, ist die Zuordnung ihres Inhalts zum Mitschnitt:

- Die XML enthält **643 verschiedene numerische IDs**. Alle **78** im Feld für Music-Handle 23 beobachteten Modell-IDs und alle **20** beobachteten Komponenten-IDs finden sich darin. Das grenzt die benutzten Teile der Vorlage ein; es bedeutet nicht, dass alle 643 IDs für ein Menü nötig sind.
- In der Ansicht `audioHmiState` 24 bezeichnet Modell **444** die Quelle, **445** den Interpreten, **446** laut XML das Album-Textfeld und **447** den Titel. Modell **458** trägt die Playlist. Ereignis **660** verweist auf die Textmodelle **653/654**, Ereignis **661** auf Statuszeilentext **655**. Die Sammlung nennt die Ereignisnummern bereits, aber nicht diese Bindungen.
- Der Car Data Service (CDS) zeigt den Bedienpfad **Media/Radio → Listenindex 7 → 8 → sichtbarer Kontext 50034**. `50034` ist ein beobachteter Menükontext, **nicht** die gesuchte Objekt-ID des Startmenüeintrags und nicht die Quelle der Titeltexte.
- Der vollständige archivierte Etch-Scan zählt **170 von der HU ausgehende Nachrichten ohne Antwortbezug**: 155 CDS-Änderungsmeldungen, neun HMI-Ereignisse, vier Bedienaktionen und je eine AV-Verbindungsfreigabe bzw. Playerzustandsanforderung. Davon getrennt sind 449 HU-Nachrichten *mit* Antwortbezug. Bei 426 davon findet der Scan eine passende Handy-ID; das bedeutet wegen der ID-Wiederverwendung nicht automatisch eine eindeutige Paarung.

*Belege:* `B3/resources/HANDLE23_CORRELATION.md`, `B3/forensic/rhmi_music/B3_ETCH_CORRELATION_PACING.json`, `B3/forensic/F20_CONNECTED_MUSIC_END_TO_END_TIMELINE.md`; [Music-Feldkatalog](../technology-audit-main/technology-audit-main/audits/bmw-rhmi-music-handle23-field-2026-11-21/README.md) und [CDS-Menüpfad](../technology-audit-main/technology-audit-main/audits/bmw-cds-menu-path-field-2026-11-21/README.md).

## 5. iDriveSim: Was mit PiDrive schon gelang – und auf welcher Seite

Die Sammlung beschreibt iDriveSim als Labor-HU mit SAS-Stub. Darüber hinaus sind folgende **Laborergebnisse**, nicht Fahrzeugergebnisse, dokumentiert:

- **Eigener Connected-App-Eintrag:** Ein TCP-Testtelefon registrierte `me.pidrive.app`. Nach rund zwölf Sekunden erschien **PiDrive** unter Media/Radio in der HU-Vorschau; die Auswahl öffnete die Musikansicht mit dem Text `RHMI Field Probe`. Das unterscheidet sich vom ebenfalls in der Sammlung gezeigten Fahrzeug-Screenshot „PiDrive Menü“: Dort stammt der Text aus dem **Bluetooth-Audio-Albumfeld**, nicht aus einer eigenen RHMI-App. [PiDrive-Laborbericht](../iDriveSim-main/iDriveSim-main/docs/lab-results-20261121-pidrive-am-register.md)
- **Bedienung in beide Richtungen:** Im Dual-ESP-Lauf blieb die Musikansicht **63,25 s** im Zustand `RUNTIME_ACTIVE`; beide Aktionen **336 und 248** kamen zurück und wurden quittiert. Der vorherige Lauf mit einem rund 92 kB großen Vorlagen-Upload endete nach **6,04 s** ohne aktive Ansicht. Der erfolgreiche Lauf verwendete eine bereits bekannte Vorlage ohne Upload. Das belegt einen Unterschied im Labor, kein Upload-Limit der echten HU. [Dual-ESP-Vergleich](../iDriveSim-main/iDriveSim-main/docs/lab-results-2026-11-21-music-np-spine.md)
- **Echtes Handy am Simulator:** Im Beobachtungsmodus konnte iDriveSim die echte OnePlus-Signatur als gültig prüfen. In zwölf Minuten kamen **291 Watchdog-Echos** hinzu, ohne Verbindungsende; dennoch blieben App-Registrierungen und `setData` bei null. Das spätere B3-Profil enthält **176 Capabilities**. Auch mit diesem Profil war die OnePlus-Verbindung im dokumentierten Versuch nur kurz aktiv; ein stabiler echter Handy-Menülauf ist damit nicht bewiesen. [Signaturprüfung und Dauertest](../iDriveSim-main/iDriveSim-main/docs/lab-results-2026-11-21-csr-observe.md) · [B3-Profil](../iDriveSim-main/iDriveSim-main/docs/FIELD-CAPS.md) · [Versuch mit Feldprofil](../iDriveSim-main/iDriveSim-main/docs/lab-results-20261121-oneplus-realbt.md)

Damit bleibt für das eigene Menü genau der bereits in C12 benannte **Feldnachweis** offen: eigens gesetzter RHMI-Text auf dem Originaldisplay **und** eine am eigenen Client empfangene und quittierte Bedienaktion.
