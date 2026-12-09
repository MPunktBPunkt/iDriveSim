# BMW F20: SAS-Authentisierung zwischen OnePlus und iDrive

Stand: 9. Dezember 2026. Fahrzeug: BMW 118d F20 LCI (2017), NBT-Evo-Head-Unit (HU). Untersucht wurden vorhandene Aufzeichnungen und öffentliche Zertifikatsdaten; für diese Auswertung wurde kein neuer Handy- oder Fahrzeuglauf gestartet.

**Ergebnis:** Im Feldmitschnitt B3 hat das Handy **19 Zertifikatsanfragen** gestellt. Die echte HU hat 19 Challenges geliefert. Auf 18 davon folgten eine Signatur des Handys und eine eindeutig zugeordnete positive Antwort der HU. **Alle 18 Signaturen wurden mit dem öffentlichen Feldzertifikat erneut erfolgreich geprüft.** Für die letzte Challenge ist weder ein zugehöriges Login noch eine Ablehnung aufgezeichnet. Der positive Befund gilt für den aufgezeichneten MyBMW-/AAIdrive-Pfad, nicht für einen unabhängigen PiDrive-Client und nicht für beliebige Menüressourcen.

Zwei Details ändern die Lesart älterer Berichte: Die gelegentlich genannten **12** Zertifikatsanfragen sind eine Unterzählung durch die Fragmentverarbeitung. Und die am 18. November aufgezeichnete negative Login-Antwort ist anhand ihres Etch-Typs eine **`BMWRemoting.SecurityException`** – der Methodenname `_result_sas_login` kommt sowohl bei Erfolg als auch bei Ablehnung vor.

## 1. Was SAS prüft – und was nicht

SAS bezeichnet hier die App-Authentisierung des BMW-Connected-Apps-Dienstes `BMWRemoting`. Der untersuchte Bluetooth-Pfad besteht aus mehreren getrennt messbaren Schritten:

- **Bluetooth-Kopplung** bestätigt den Bluetooth-Peer, nicht die Berechtigung einer App. Der numerische Bluetooth-Passkey ist nicht die SAS-Challenge.
- **Serieller Transport:** Auf dem untersuchten F20 lief B3 über den Bluetooth-RFCOMM-Kanal 6. Innerhalb dieses Datenstroms multiplexiert BCL mehrere logische Clients. BCL-Ziel **4004** trägt die Apache-Etch-Fernaufrufe; **5001** ist der davon unabhängige Watchdog. Ein BCL-ACK, ein Echo oder der BCL-Handshake ist keine SAS-Antwort.
- **SAS authentisiert den App-Kontext** auf dem logischen Etch-Kanal. Die HU sendet die Challenge, die Handyseite liefert die signierte Antwort. Im Relay ist die Etch-Nutzlast lesbar. Das sagt nichts darüber aus, ob der darunterliegende Bluetooth-Funklink verschlüsselt war.
- **Autorisierung und Nutzung folgen danach:** Eine akzeptierte Anmeldung erteilt nicht automatisch alle Rechte für Fahrzeugdaten, Medien oder die Remote-Bedienoberfläche (RHMI). Ein zugelassenes Layout, ein registrierter Menüeintrag und eine vom Handy quittierte Bedienaktion sind jeweils eigene Befunde. Audio über Bluetooth ist nochmals getrennt.

**Rollen auf dem Handy, aus dem Quellcode-Audit:** AAIdrive/IDriveConnectKit kann selbst Etch-Client sein und die Security-Komponente des Handys nutzen. Im CarAPI-Modell spricht Connected stellvertretend für eine App mit der HU. In beiden Fällen können außen dieselben `sas_*`-Methoden erscheinen. Ein Paket, ein Zertifikatsname oder eine Spotify-Modellaktualisierung identifiziert daher nicht den Android-Prozess, der den einzelnen Signaturaufruf ausgeführt hat. Die historischen Classic-Connected-Versionen mit exportiertem Binder-Dienst und der untersuchte moderne MyBMW-Signierpfad sind unterschiedliche Implementierungen. Ein betriebsbereiter Tunnel allein bedeutet nach dem AAIdrive-Quellcode noch nicht, dass die App ihre Security-Komponente als bereit betrachtet.

## 2. Der bestätigte Ablauf auf einem logischen Kanal

Erstes vollständiges B3-Beispiel. `P@…` bezeichnet einen Offset im Rohstrom Handy → HU, `H@…` einen Offset im separaten Rohstrom HU → Handy. Die Offsets markieren Nachrichtenanfänge laut Etch-Auswertung, keine Uhrzeiten.

| Schritt | Richtung und Nachricht | Beleg und Bedeutung |
|---|---|---|
| 1 · App-Kontext vorlegen | Handy → HU: `sas_certificate`, erstes Beispiel `P@0xa2` | Das Datenfeld enthält ein PKCS#7-Zertifikatsbündel. Alle 19 Aufrufe waren über BCL-Fragmente verteilt. Ein Fragment ist weder ein vollständiges Zertifikat noch ein zweiter Versuch. |
| 2 · Challenge erhalten | HU → Handy: `_result_sas_certificate`, `H@0x6c` | Die zugehörige Antwort liefert **16 Byte**. Erst ein vollständig dekodiertes Bytefeld ist der Challenge-Beleg; eine typisierte Ausnahme als Resultat ist keine Challenge. |
| 3 · Besitz des Signierschlüssels nachweisen | Handy → HU: `sas_login`, `P@0x18a0` | Das Signaturfeld ist **512 Byte**, passend zu RSA-4096. Nicht mit der Größe der umgebenden Nachricht verwechseln: Im negativen Referenzlauf sind es z. B. 551 Byte Etch bzw. 559 Byte mit BCL-Header. Der private Schlüssel wird nicht übertragen. |
| 4 · Entscheidung der HU lesen | HU → Handy: `_result_sas_login`, `H@0xc3` | Erfolg ist die **zugeordnete reguläre Void-Antwort**: Der Aufruf liefert laut Schnittstelle keinen Anwendungswert. Ein gleichnamiges Resultat mit Ausnahme bedeutet keinen Erfolg. Ein gesendetes Login ohne passende Antwort bleibt offen. |
| 5 · Wirksamen Zugriff getrennt bestätigen | Handy ↔ HU: z. B. `rhmi_getCapabilities` | Im erfolgreichen B3-Ausschnitt folgt eine verwertbare Antwort von **5.306 Byte**, danach u. a. App-Registrierungen und RHMI-Initialisierungen. Das belegt Nutzung nach dem Login. Es ist nicht Bestandteil der Signaturprüfung und wurde nicht nach jedem der 18 Logins vollständig beobachtet. |

Die rekonstruierte Etch-Schnittstelle kennt außerdem `sas_crl`, `sas_permission` und `sas_logout`. Im vollständigen B3-Methodenexport sind keine dieser drei Methoden verzeichnet. Ihre Existenz im Interface und die Unterstützung eines Fehlertyps im Decoder sind kein Feldnachweis für dessen Auftreten. Für USB/Android Open Accessory und ältere iOS-Zertifikatstypen gibt es Desk-Beschreibungen, aber keinen entsprechenden eigenen B3-Feldnachweis; die folgenden Messwerte gelten für Android über Bluetooth.

## 3. Zertifikate und kryptografischer Nachweis

**Zwei Zertifikatsrollen:** `APP_AUTH` liefert den öffentlichen Schlüssel, mit dem sich die Challenge-Antwort prüfen lässt. Das zusätzliche `APP`-Zertifikat beschreibt laut Zertifikats-/Quellcode-Audit den Anwendungskontext, u. a. Berechtigungen und freigegebene RHMI-Beschreibungen, Bild- und Textressourcen (`SAS.Digests.*`, SHA-256). Der für eine RHMI-Cacheabfrage verwendete Ressourcenhash ist nicht der SAS-Login-Digest.

**Öffentliches APP_AUTH-Blatt aus B3**, direkt aus `forensic/SAS_CERTIFICATE.der` gelesen:

| Eigenschaft | Wert |
|---|---|
| Subject-CN / Issuer-CN | `a4a_app_BMWTouchCommand_Connection_00.00.10` / `a4a_android-ca` |
| Öffentlicher Schlüssel / DER-Länge | RSA, **4.096 Bit** / **1.348 Byte** |
| X.509-Seriennummer | `0x0AA9`; nicht der APP_AUTH-Typwert |
| Eingetragene Gültigkeit (UTC) | 31.10.2014 23:00:00 bis 30.07.2015 22:00:00 |
| Signatur des **Zertifikats** / Signatur der **SAS-Antwort** | `sha1RSA` / RSA PKCS#1 v1.5 mit `DigestInfo` für MD5 – zwei verschiedene Signaturen |
| SHA-256 des DER-Blatts | `991517428f7f5213897a9538e5deef7666ab3bc246a19b3a4289b04158626877` |

Das im Blatt eingetragene Gültigkeitsende liegt vor dem Zeitstempel des Feldmitschnitts. **Gemessen sind das Datumsfeld und die positive HU-Antwort.** Nicht gemessen wurden HU-Uhr, verwendeter Vertrauensanker, interne Gültigkeitsprüfung oder Entscheidungskriterien für andere Zertifikate. Insbesondere erklärt das Datum für sich nicht die Fehlermeldung im separaten Negativlauf.

**Was die 19 Zertifikatsfelder unterscheidet:** Das komplette öffentliche APP_AUTH-Blatt kommt in allen 19 Bündeln byteidentisch vor. Verglichen wurde nur das übertragene PKCS#7-Feld, ohne Etch-Nachrichten-ID. Es gibt **sieben unterschiedliche Bytefolgen, aber sechs verschiedene Zertifikatssätze**:

| Weiteres App-Blatt im Bündel (CN hier verkürzt) | Länge des übertragenen Felds inkl. PEM-Kodierung | Anfragen |
|---|---:|---:|
| `myBMW.perm … applicationmanager` | 6.087 B | 2 |
| `bmwconnected … news` | 6.311 B | 2 |
| `myBMW.perm … cdsbaseapp` | 6.648 B | 6 |
| `mobile … com_smartthings_android` | 6.774 B | 5 |
| `bmw_one_app … calendar` | 6.843 B | 2 |
| `spotify … com_spotify_music` | 8.001 B | 2 |

Beim CDS-Bündel enthalten die zwei Bytevarianten (2× bzw. 4×) dieselben drei Zertifikate in anderer Reihenfolge. **Sechs Zertifikatssätze bedeuten nicht sechs registrierte Menüs.** Insbesondere ist der Name Spotify im SAS-Bündel tatsächlich vorhanden. Im App-Manager des erfolgreichen B3-Laufs war Spotify trotzdem keine sechste Registrierung; in der Musikoberfläche erschien Spotify als Quelle in RHMI-Modell 444.

**Öffentliche Prüfung der archivierten Antworten:** Für den beobachteten Android-Typ `APP_AUTH` ist der typbezogene Wert `0x02000000` (Bytes in dieser Reihenfolge). Für die Verifikation ergibt sich der Soll-Digest als `MD5(Challenge XOR MD5(Typbytes))`. Weder die X.509-Seriennummer `0x0AA9` noch der Bluetooth-Passkey sind Eingaben dafür. Das gleichnamige historische Simulator-Logfeld `serial_u32=33554432` bezeichnet hier den **effektiven Typwert**, nicht die Blattseriennummer.

Am 09.12. wurden die 18 Signaturdateien nach ihrem SHA-256 mit dem archivierten Prüfindex verbunden, die Digests aus den zugeordneten Challenges neu berechnet und die Signaturen mit dem **öffentlichen** DER-Schlüssel geprüft. Ergebnis: **18/18 Dateihashes stimmen, 18/18 Digests stimmen, 18/18 Signaturen gültig**. Negativkontrolle: Bei Änderung genau eines Digestbits und unveränderter Signatur scheitern **18/18** Prüfungen. Die frühere [Rohstrom-Gegenprüfung](F20-HANDY-HU-VERBINDUNG-FACTS.md) fand außerdem jede der 18 verwendeten Challenges und Signaturen genau einmal im jeweiligen Richtungsstrom. Das belegt Schlüssel und signierte Daten, **nicht** die komplette BMW-Vertrauenskette, die Herkunft des privaten Schlüssels oder die interne HU-Firmware.

## 4. Warum B3 19 Anfragen, aber nur 18 Logins enthält

Das Relay hat 22 Starts aufgezeichnet. Nur Start **2** und **4** tragen bidirektionale App-Daten. Der CSV-Export nummeriert genau diese zwei datenführenden Abschnitte als `connect_attempt` **1** und **2**. Die Dateinummern sind keine widersprüchlichen Versuchszahlen.

| Abschnitt | Zertifikat → Challenge | Login → positive HU-Antwort | Logische BCL-Clients |
|---|---:|---:|---|
| Relay-Start 2 | 10 → 10 | 10 → 10 | Je ein vollständiger Vorgang auf 10–19 |
| Relay-Start 4 | 9 → 9 | 8 → 8 | Vollständig auf 10–17; auf 18 nur Zertifikat und Challenge (`H@0x1afc8`) |
| Übrige 20 Starts | 0 → 0 | 0 → 0 | Je 56 Byte in Hinrichtung, keine Rückbytes laut Relay; keine beobachteten SAS-Rejects |

**Zuordnungsschlüssel:** Relay-Verbindung und Sitzungsepoche, BCL-Kanalpaar, Richtung, Methode sowie Etch-`_messageId` ↔ `_inReplyTo`. Die 18 Logins haben nur **16 unterschiedliche Nachrichten-IDs**. Zwei IDs kommen auf den Clients 14/15 bzw. 15/16 doppelt vor. Mit der ID allein wären vier Zuordnungen mehrdeutig; mit dem vollständigen Kontext sind alle 18 eindeutig. Die parallelen Clients sind beobachtet. Ob genau so viele für eine funktionierende App nötig sind, wurde nicht getestet.

**Was die verschiedenen Zähler zählen** (Reihenfolge: Zertifikatsaufruf / Challenge / Login / positive Login-Antwort):

- `b3.jsonl`, während der Aufnahme erkannte Methoden: **0 / 2 / 18 / 2**. Die Byteereignisse dieses Logs bleiben zur Segmentierung der Rohströme brauchbar.
- Älterer forensischer Teilindex `forensic/ETCH_TIMELINE.json` und der darauf basierende Bericht: **12 / 19 / 18 / 18**. Die Zahlen vor Deduplizierung in `forensic/ANALYSIS_SUMMARY.json` sind wiederum keine Zahl von Dialogen.
- Vollständige Rekonstruktion aus beiden Richtungsdateien, bestätigt durch `etch_messages_full.csv` und den [B3-Decodertest](../iDriveSim-main/iDriveSim-main/tests/iDriveSim.IntegrationTests/BridgeDecoderB3Tests.cs): **19 / 19 / 18 / 18**. Das sind 74 SAS-Nachrichten, nicht 74 Anmeldeversuche.

Die Differenz von sieben liegt vollständig in Relay-Start 4. Von allen 19 Zertifikatsnachrichten bestehen 17 aus zwei BCL-Fragmenten und zwei aus drei. Der Abgleich mit `forensic/RAW_FRAME_INDEX.jsonl` und dem alten Parser zeigt **einen** durch einen abschnittsübergreifenden DATA-Eintrag übersprungenen Anfang (Client 10), **drei** beim Kanalwechsel vorzeitig abgeschlossene Nachrichten (13, 14, 16; jeweils 4.000 Byte) und **drei** mit Fragmenten eines anderen Kanals auf die scheinbar richtige Länge gebrachte Nachrichten (12, 15, 17). Ein plausibles Längenfeld ist also kein Beleg für eine richtige Rekonstruktion. Die 18 Signaturprüfungen werden durch diese Korrektur der Zertifikatszählung nicht zu 19.

## 5. Zeitverhalten auf der Fahrzeugseite

Zeitbasis ist ausschließlich `B3/btmon/phone87_hci1.btsnoop`: Trotz des Namens ist das der **zum Fahrzeug gerichtete Relay-Adapter**. Für Übergänge wurde der HCI-Record mit dem letzten Byte der ersten Nachricht bis zum Record mit dem ersten Byte der zugeordneten Folgemeldung gemessen. Damit werden weder Uhren verschiedener Rechner noch Offsets der beiden Richtungsdateien voneinander subtrahiert.

| Gemessener Abschnitt | n | Median | Beobachtete Spanne |
|---|---:|---:|---:|
| Ende Zertifikatsnachricht → Beginn Challenge | 19 | 208 ms | 170–523 ms |
| Ende Challenge → Beginn Login | 18 | 867 ms | 201–3.379 ms |
| Ende Login → Beginn positive HU-Antwort | 18 | 150 ms | 105–523 ms |
| Erstes Zertifikatsbyte → letztes Byte der positiven Login-Antwort | 18 | 1.859 ms | 743–5.431 ms |

**Nachprüfbares Beispiel, 21.11.2026 UTC:** Record **539**, Zertifikatsende `11:35:14.821682`; **547**, Challenge `11:35:15.023152`; **548**, Login `11:35:15.226396`; **550**, Accept `11:35:15.333661`. Die drei Abstände betragen **201,470 / 203,244 / 107,265 ms**. Die Nummerierung beginnt bei 1 und zählt alle HCI-Recordtypen. Alle 74 Nachrichten sind auf dieser Strecke zuordenbar; auf der handyseitigen `hu131_hci2.btsnoop` sind alle 18 vollständigen Dialoge bestätigt, die letzte ungepaarte Challenge dagegen nicht als vollständiger Frame zugeordnet.

Der längste Medianabschnitt ist **Challenge → Login**. Er enthält Handy, Transport und Relay; das ist weder die reine RSA-Rechenzeit noch ein zulässiger Timeout-Sollwert. Auch das Maximum von 5,431 s ist kein allgemeines Fahrzeuglimit.

## 6. Positive und negative Kontrollen: Was wann belegt war

| Datum und Aufbau | Beobachtung | Belastbare Aussage |
|---|---|---|
| 15.11. · Originalhandy → F20, Telefonsitzung S-B | 16-Byte-Challenge, 559-Byte-Loginrahmen, positive Antwort nach **99 ms**, anschließend 5.306 Byte Capabilities. Der Bericht vom 16.11. nennt **531 ms** für den Bootstrap bis zur Login-Antwort. | Der autorisierte Weg funktionierte schon vor B3. Ausgehende Daten wurden im Telefontextlog teilweise nur mit ihrer Länge geloggt: kein zweiter vollständiger Krypto-Datensatz. |
| 15.11. · separater F20-Transportversuch P0 / separater Challenge-Labortest | P0: **173,6 s**, 67 Watchdog-Anfragen, 63 Echos, kein unaufgeforderter App-Dialog. Im Labor: sieben gesendete Challenges, kein beobachtetes Login trotz grüner Anzeige. | Transport und App-Anzeige sind keine Login-Belege. Es handelt sich um zwei verschiedene Versuche. |
| 16.11. · Originalhandy → simulierte HU | Im ersten grünen Lauf zehn Challenge-Antworten und zehn positive Loginantworten, anschließend App-Verkehr. | Der Simulator akzeptierte; kein Urteil der Original-HU. |
| 18.11. · Laborclient → echter F20 | Zwei Läufe mit **28/28** bzw. **16/16** Watchdog-Echos. Zertifikatsantwort: Fehler („invalid or expired“), 98 Byte; Loginantwort: „no app certificate yet“, 107 Byte; Capabilities-Ausnahme: **88 statt 5.306 Byte**. | Echte Ablehnung bei funktionierendem Transport. Das damalige lokale `SAS_AUTHENTICATED` war ein Fehlbefund. Im ersten Original-HCI-Log weist der typisierte Login-Rückgabewert **`SecurityException`**, nicht `ServiceException`, aus. Die Meldung nennt keine eindeutige Ursache für die Zertifikatsablehnung. |
| 20.11. · Gate A, OnePlus/MyBMW im Labor | Archivierter Prüfbericht: **8/8** Signaturen aus acht logischen Kanälen gültig. Das darin genannte Rohlog `/tmp/hu_pre_browse.jsonl` liegt unter diesem Namen nicht im ZIP. | Historischer Labornachweis; nicht die 18 B3-Feldsignaturen und nicht als heute erneut aus diesem Rohlog geprüft zu zählen. |
| 21.11. · B3 Arm B, Originalhandy → Relay → echter F20 | **18 Accepts**, davon **10 + 8** in zwei Verbindungsabschnitten; geschützte App-Funktion im ersten Abschnitt genutzt. | Gate B für den autorisierten Pfad geschlossen; spätere Offline-Verifikation vervollständigt die Beweiskette **desselben** Feldlaufs. |
| 21.11. · B2-A, drei separate TX-Kontrollen | Je **146 Byte** Testanfrage, **98 Byte** Fehlerantwort, `CERTIFICATE_REJECTED`; kein App-Bootstrap. Die Protokolle liegen im B3-Verzeichnis. | Nicht zu den 19 Relay-Anfragen addieren. Kein Standalone-Accept, aber auch kein Beweis, dass jeder denkbare eigenständige Client abgelehnt würde. |
| 22./23.11. · nachträgliche Audits | B3-Feldprüfung abgeschlossen; spätere Trennung zwischen Feature-Zertifikat, APP_AUTH-Signierschlüssel und Credential-Provider. | Keine weitere Feldfahrt. „Offline-Verifikation offen“ in älteren Dokumenten ist überholt. |

**Primärbeleg für den Fehler vom 18.11.:** Im `hci1.btsnoop` des `FIELD_AUTH_PROBE_20261118T061541Z` liegt die Etch-Loginanfrage bei Dezimaloffset **2835**, Länge **551**; das zugehörige negative Etch-Resultat bei **3509**, Länge **107**. Der [Regressionstest mit dem Originalrecord](../iDriveSim-main/iDriveSim-main/tests/iDriveSim.IntegrationTests/CaptureSasEvidenceTests.cs) liest den Typ des Ergebnisfeldes. Er unterscheidet diesen realen Befund von synthetisch getesteten Fehlern (`_Etch_RuntimeException` usw.). Ein Methodenname oder ein als Freitext wiedergegebener Exception-Name reicht nicht als Typbeleg.

## 7. Was die OnePlus-Aufzeichnungen mit iDriveSim aussagen

Am **21.11. um 10:11:50,357 UTC** protokollierte iDriveSim mit dem echten OnePlus im Modus `Observe`: `Authenticated`, **`verify=VALID`**, `rsa_ok=true`, Signaturlänge **512**, Signer-CN wie im Feld. Der Schnappschuss zählt zwei Zertifikatsaufrufe und ein Login. Er belegt die **lokale** Signaturprüfung; der Beleg für die Fahrzeugakzeptanz stammt aus B3, nicht aus diesem JSON.

Im separaten Zwölf-Minuten-Protokoll stieg der Watchdog-Zähler von **90 auf 381** (+291), ohne EOF-Marker; der Endzustand war `Authenticated`. Trotzdem blieben `am_registerApp` und `rhmi_setData` bei null, und AAIdrive wechselte ungefähr alle **2–5 s** die Verbindungsanzeige. Auf Etch-Ebene folgten auf gültige Anmeldungen eine kleine Capabilities-Antwort (damals etwa **315 Byte / 12 Einträge**), Kanalschluss und Neuanmeldung. Eine ältere Minutenauswertung vom 20.11. zeigt dasselbe Muster (+25 Watchdog-Echos, kein EOF). **Daraus folgt keine falsche Signatur und kein Beweis für Bluetooth-Abbrüche im Sekundentakt.** Das spätere B3-Profil enthält **176 Einträge**. Ein weiterer OnePlus-Lauf mit Feldprofil erreichte kurz BCL Active, aber keine stabilen Menüupdates; dort ist `pipe_closed` belegt. Der kleine Capabilities-Stub erklärt also nicht pauschal alle späteren Abbrüche.

**So liest man die neue Diagnose:** `request-observed` heißt nur, dass die Anfrage übertragen wurde. `challenge-observed` belegt die Challenge. `verdict=accepted` benennt die zugeordnete reguläre HU-Antwort auf dem Draht. `status=exception` mit dekodiertem Typ ist eine Fehlerantwort. `sas_verify_observed_valid` ist dagegen ein **lokales** Prüfurteil des Simulators. Ohne eindeutige Korrelation bleibt eine Antwort `unknown`/`unresolved`. Im Simulatormodell sind `AcceptAny`, `Observe` und `Strict` verschiedene Prüfmodi; insbesondere erzwingt `Observe` das Prüfurteil nicht. Keiner dieser Modi ist ein Ersatz für die originalen Zertifikats- und Berechtigungsregeln des F20.

Für einen Flackerfall im Bericht zuerst **dieselbe Verbindung und denselben logischen Kanal** verfolgen: Kam auf die Zertifikatsanfrage eine Challenge oder eine Ausnahme? Kam auf das Login ein reguläres Ergebnis, eine Ausnahme oder nichts? Lief danach der Watchdog weiter, während nur Etch neu öffnete, oder gibt es tatsächlich einen RFCOMM-/HCI-Trennbeleg? **Erst nach bestätigtem Accept** ist die fehlende Menüanzeige sinnvoll bei Capabilities, App-Manager und RHMI weiterzusuchen.

## 8. Grenzen und Quellen

- **Geschlossen:** Nachrichtenfolge, Richtungen, Signaturlänge, öffentlicher Schlüssel, Digestverfahren und echte HU-Akzeptanz des untersuchten Android-Pfads. **Offen:** produktive Herkunft des privaten Schlüssels, vollständige HU-Prüfpolitik (u. a. Uhr und Widerruf), Mindestzahl der Kanäle, Verhalten anderer HU-/Handyversionen und Annahme eines unabhängigen Clients (Gate B2).
- **Handy-Architektur:** Ein lokaler nativer Signaturpfad im untersuchten MyBMW-Code ist belegt; sein Vorhandensein ist kein Laufzeitnachweis für den konkreten Schlüsselprovider in B3. Die ältere Gleichsetzung des eingebetteten **RSA-1536-Feature-Zertifikats** mit dem **RSA-4096-APP_AUTH-Signer** ist widerlegt. Ein Zertifikatsname, eine Fahrzeugidentität oder ein Capture enthält nicht dadurch den privaten Schlüssel.
- **Evidenzhierarchie:** Feld-Rohstrom und HCI-Datei → eindeutig korrelierte Nachrichten → öffentliche kryptografische Prüfung. Abgeleitete Zähltabellen, UI-Status, Simulatorurteile und Desk-Audits sind mit ihrem jeweiligen Geltungsbereich zu verwenden. Die 18 zeitlich gemessenen, 18 von der HU akzeptierten und 18 offline verifizierten Logins sind dieselben Fälle, nicht 54 unabhängige Erfolge.

**Archivpfade:** Im [Analyzer-ZIP](../esp32.bt-analyzer-main.zip) ist `Z/` = `esp32.bt-analyzer-main/docs/`; `B3/` = `Z/evidence/FIELD_B3_GATEB_20261121T112446Z/`.

- **B3-Originale:** `B3/b3.jsonl`, `B3/raw/phone_to_hu.bin` (417.174 B; SHA-256 `86272e98c3d8d6f123159c48c557b6e47b4be9ff6c39735995eb32db3a5c158c`), `B3/raw/hu_to_phone.bin` (110.651 B; `0ca169d1abaebd69a6a34e5c04d9ed3a7b01ba775c94752569c455de6d37ab2d`), `B3/btmon/phone87_hci1.btsnoop` und `B3/btmon/hu131_hci2.btsnoop`.
- **B3-Auswertung:** `B3/etch_messages_full.csv` (SHA-256 `eaca2f7dc075d5834a2db52c0c7230200d471c1fecd8524a8d3fc8ab7c55b1c9`); älterer Teilindex `B3/forensic/ETCH_TIMELINE.json`; Fragmentbelege `B3/forensic/RAW_FRAME_INDEX.jsonl`; öffentlicher Prüfindex `B3/forensic/SAS_CRYPTO_VERIFY.json` und Blatt `B3/forensic/SAS_CERTIFICATE.der`. Für die B2-A-Kontrollen: `B3/SAS_EVAL.md`, `B3/sas_b2a_tx.jsonl` und die zwei datierten `sas_b2a_tx_*.jsonl`.
- **Historische Primär- und Begleitquellen:** `Z/bluetooth_20261115_102058_28027.log`, `Z/analysis/DEEP_FORENSIC_ETCH_SAS_20261116.md`, `Z/evidence/FIELD_P0_HOLD_20261115T132501Z.md`, `Z/evidence/LAB_SAS_CHALLENGE_20261115.md`, `Z/evidence/LAB_F20SIM_11C_20261116T1704Z_hu.jsonl`, `Z/evidence/FIELD_AUTH_PROBE_20261118T061541Z/hci1.btsnoop`, `Z/evidence/FIELD_DUMP_20261118T061746Z/bcl.jsonl`, `Z/analysis/DEEP_FORENSIC_FIELD_AUTH_REJECT_20261118.md`, `Z/analysis/SAS_PAD_RSA_VERIFY_LAB_20261120.md`.
- **Technology-Audit:** [SAS-Schnittstelle, Zertifikatsrollen und Handy-Pfade](../technology-audit-main/technology-audit-main/audits/bmw-connected-sas-auth-2026-11-06/AUDIT-REPORT.md), [Feld-Kryptoabschluss](../technology-audit-main/technology-audit-main/audits/bmw-sas-auth-field-crypto-2026-11-21/README.md), [Korrektur zur Herkunft des Signierschlüssels](../technology-audit-main/technology-audit-main/audits/libaudio-signchallenge-pipeline-2026-11-19/PACK_A-N_EVAL_THREE_CHAINS_20261123.md).
- **iDriveSim und bestehende Facts:** [OnePlus-Observe-Einzelereignis](../iDriveSim-main/iDriveSim-main/docs/lab/observe-oneplus-sas-login-valid-20261121.json), [12-Minuten-Zähler](../iDriveSim-main/iDriveSim-main/docs/lab/csr7102-soak12m-20261121.json), [zugehöriger Laborbericht](../iDriveSim-main/iDriveSim-main/docs/lab-results-2026-11-21-csr-observe.md), [OnePlus mit Feldprofil](../iDriveSim-main/iDriveSim-main/docs/lab-results-20261121-oneplus-realbt.md), [Capture-Anleitung](../iDriveSim-main/iDriveSim-main/docs/BLUETOOTH-CAPTURE.md), [Gesamtverbindung Handy–HU](F20-HANDY-HU-VERBINDUNG-FACTS.md), [Korrekturen zur ursprünglichen Faktensammlung](iDriveNewFacts.md).
