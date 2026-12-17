# Änderungen vom 17.12.2026

An diesem Tag wurde iDriveSim in drei Schritten an den F20-Feldstand angenähert. Danach folgten zwei Nachbesserungen aufgrund von Reviews. Das Laborprofil bleibt der Standard. Kryptografie und Signaturverfahren sind unverändert. Fixtures, Logs und Doku enthalten keine VIN, GPS-Daten oder Authentifizierungsbytes.

Stand am Ende des Tages: Build mit 0 Warnungen. Alle .NET- und Python-Tests sind grün. 5 Integrationstests werden übersprungen, weil die externen Fahrzeugarchive fehlen.

## 1. Feldprofil `f20-field`

- Neues Profil `f20-field` für den TCP-Tunnel und RFCOMM. Es wird über `IDRIVESIM_PROFILE=f20-field` aktiviert (`HuProfile.cs`, `TcpEtchTunnelOptions.cs`, `LabBtSessionCoordinator.cs`).
- RHMI-Ressourcen werden abgelehnt, doppelte Registrierungen werden behandelt, und Fehler 204 wird nachgebildet (`RhmiResourcePolicy.cs`, `EtchSasStub.cs`).
- 264 CDS-Properties mit Herkunft, Wertklasse und dokumentierter Konstanz (`CdsFieldProfile.cs`, `fixtures/bmw/f20-tunnel-20261216/cds_field.json`).
- Handles wie im Feld: Startwerte AM 1, CDS 6, RHMI 21 (`HandleAllocator.cs`). Message-IDs starten mit einem synthetischen großen Startwert und zählen monoton hoch. BCL-Fragmente sind 5306 B groß; das ist die beobachtete Größe, kein Protokolllimit (`BclSessionHandler.cs`).
- Optional: Antwortlatenzen, Verzögerung des Watchdogs, CDS-Push und RFCOMM-Kanal 10 (`LatencyModel.cs`, BlueZ-Host, `bt_host_rfcomm_bridge.py`).
- Golden-Trace-Vergleich mit zwei Fahrzeugmitschnitten (`075256`, `080626`) und einem Szenario, das auf einem Bericht beruht (`fixtures/golden/f20-tunnel-*.jsonl`, `GoldenTraceTests.cs`).
- Doku: `F20-FIELD-PARITY.md`, `FIELD-CDS.md`, `NEXT_TESTS.md`, `PLAN-HU-PARITAET-20261215.md`.

## 2. Zweiter Umbau: Evidenz, Vergleich, Diagnose, CDS-Replay

Anlass war eine GPT-Bewertung. Priorität hatten zuerst der Evidence Ledger und der Comparator, danach CDS-Replay und Zustände.

- **Evidence Ledger** `fixtures/evidence/f20-field-evidence.json`: versionierte Claims mit Quelle, Gültigkeitsbereich, Implementierung und Regressionstests (`EvidenceLedger.cs`). Der Ledger wird nur von Hand gepflegt. Neue Messungen erzeugen Vergleichsberichte, ändern aber weder Ledger noch Testerwartungen automatisch.
- **Comparator** (`TraceComparator.cs`, `CoverageTests.cs`): Evidenz, Implementierung und Übereinstimmung werden getrennt bewertet. Mögliche Ergebnisse sind `MATCH`, `MISMATCH`, `UNKNOWN`, `NOT_COMPARABLE`, `PARTIAL` und `NOT_IMPLEMENTED`. CDS-Abdeckung: 105 `MATCH`, 75 `PARTIAL` (redigierte Werte), 84 `NOT_COMPARABLE` (keine Fahrzeugevidenz).
- **Session-Diagnose** (`SessionDiagnostics.cs`, `BclSessionRunner.cs`): unabhängige Zustände für Transport, BCL, Etch, Authentifizierung, AM, RHMI, CDS und Watchdog. Dazu gehört auch der gemessene Fall, dass AM nach einem RHMI-Fehler weiterarbeitet.
- **CDS-Replay** (`CdsReplay.cs`, `export_cds_replay.py`, `replay-075256.jsonl`, `replay-080626.jsonl`): 237 Messpunkte über rund 210 s und 20 Messpunkte über 2,26 s. Keine erfundene Fahrzeugdynamik. Start mit `IDRIVESIM_CDS_REPLAY=075256`.
- **Evidenzprüfung** (`review_field_evidence.py`): Neue Messungen werden gegen bestehende Claims geprüft (bestätigt, erweitert, widersprochen). Die Import- und Normalisierungsskripte vergleichen standardmäßig nur und überschreiben keine Referenzdateien mehr.

## 3. Tunnel-App-Liste, F20-App-Start und RHMI-Vorschau

- **Tunnel in der Web-Vorschau:** Mit `IDRIVESIM_TCP_ETCH_TUNNEL=1` gibt jede Tunnelverbindung ihren Stand über `PhoneMenuProjection` an die Vorschau weiter (Herkunft `tcp-etch-tunnel`). Das beginnt erst, wenn das Telefon den ersten Handle angelegt hat. Eine registrierte App erscheint mit dem gesendeten Icon in der Medienliste und verschwindet, wenn die Verbindung endet. Ist echtes Bluetooth aktiv, bleibt Bluetooth maßgeblich.
- **Rückweg** über die neue Klasse `TunnelPhoneControl`: eine Warteschlange pro Verbindung, geschrieben wird nur aus der Schleife der jüngsten Verbindung. Geschlossene Verbindungen und fremde Quellen bekommen nichts (`TcpEtchTunnelConnection.cs`, `TcpEtchTunnelHost.cs`, `TcpEtchTunnelHostedService.cs`, `ServiceCollectionExtensions.cs`).
- **F20-App-Start:** Wählt man die App an, sendet der Simulator `am_onAppEvent`. Die Nachricht passt Feld für Feld zum Mitschnitt `075256` (Ereignis 89). Das redigierte Fixture liegt in `fixtures/golden/f20-am-onappevent-075256.json`, der Vergleich steckt in `AppStartTests.cs` und `EtchFieldReader.cs`. Die Reihenfolge der Felder spielt keine Rolle, die Message-ID gilt als variabel. Neuer Ledger-Claim `F20-AM-002`. Was der F20 nach dem App-Start anzeigt, ist nicht gemessen. Die App-Ansicht in `HuRuntime` ist daher als INFERENCE gekennzeichnet.
- **RHMI-Vorschau:** Eine vom Simulator abgelehnte DESCRIPTION wird nur für das Vorschaumodell gemerkt (`RhmiLayoutBook.RememberRejected`) und wird nie zu einem HU-Menü. Neuer Endpunkt `GET /api/rhmi/preview-model` ohne Rohbytes, `ident`-Werte oder Handles (`RhmiPreviewModel.cs`, `HuRuntimeApi.cs`). Neue Debug-Karte „RHMI-Vorschau“ mit 800×480-Canvas, Wasserzeichen „Modell“ und PNG-Export (`rhmi-preview.js`, `index.html`). Bildgrößen werden in `PhoneGraphicStore.cs` gelesen.
- Tests: `TunnelProjectionTests.cs`, Web-Test für den Endpunkt, Ende-zu-Ende-Test über echtes TCP.

## 4. Nachbesserung nach der Review der Vorschau

- **Ablehnungs-Hinweis eingegrenzt:** Die Vorschau zeigt eine Ablehnung nach der Modellregel `F20-RHMI-003` (INFERENCE). Am F20 gemessen sind nur zwei bestimmte eigene DESCRIPTIONs (`F20-RHMI-001`, 4063 und 930 B). Neuer Banner: „Vom Simulator abgelehnt (Modellregel). Im Feldtest scheiterten bisher zwei eigene DESCRIPTIONs.“
- **Herkunft maschinenlesbar:** Der Endpunkt hat einen Block `evidence`. `structure` und `texts` sind `PHONE_INPUT`, `geometry` ist `CAR_MEASURED` (`F20-CAPS-001`), `layout` ist `MODEL`, `rejection` ist `SIM_RULE` (`F20-RHMI-003`). Jede abgelehnte App trägt zusätzlich `apps[].rejection`.
- **Test für die Verbindungsreihenfolge:** `Return_path_follows_the_newest_connection_and_never_reuses_an_old_writer` prüft die Verbindungen A, B und C. Eine neue Verbindung C bekommt den Start. Wird danach die alte Verbindung A geschlossen, bleibt C aktiv.

## Offen

- Physische Bluetooth-Abnahme am BlueZ-Laborhost, einschließlich MTU-Messung und Kanalwechsel.
- Praktischer Abgleich mit der Android-Basic-App im Feldprofil.
- Wie der F20 nach `am_onAppEvent` reagiert, ist nicht gemessen (UNKNOWN).
- Damit „am F20 abgelehnt“ für eine bestimmte DESCRIPTION belegt werden kann, müssen die Prüfsummen der zwei gemessenen DESCRIPTIONs von Hand in den Ledger eingetragen werden.
