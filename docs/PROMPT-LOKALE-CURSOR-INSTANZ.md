# Prompt für die lokale Cursor-Instanz (iDriveSim im Labor)

Den Block unten vollständig in den Agent-Chat der lokalen Cursor-Instanz kopieren, die das Git-Repository `iDriveSim` und den BlueZ-Laboraufbau erreicht.

---

```text
Du arbeitest im Git-Repository iDriveSim auf dem Laborrechner. Antworte auf Deutsch.

## Ausgangslage

In einer anderen Umgebung (Windows, ohne Git, ohne Bluetooth-Hardware) wurde iDriveSim weiterentwickelt.
Ich lege dir den geänderten Projektstand als Ordner bereit: <PFAD_ZUM_GELIEFERTEN_STAND>
(ein Abbild des Repos, Wurzel mit iDriveSim.sln). Dort waren keine Git-Metadaten vorhanden; alle Dateien
tragen dasselbe Änderungsdatum. Die tatsächlichen Änderungen ermittelst du deshalb selbst per Diff.

Dazu gehören die Bluetooth-Diagnose (neu in dieser Runde), die PiDrive-Menü-Arbeitsumgebung, die
Kopplungsanzeige im Debug-Tab sowie Dokumentation. Hauptdokumente:
- docs/BLUETOOTH-CAPTURE.md         Bedienung, Dateien, Grenzen, Abnahmeablauf der Aufnahme
- docs/HANDYSTEUERUNG-TESTPLAN.md   Plan für den Nachweis der Handysteuerung
- docs/PIDRIVE-MENU.md, docs/PHONE-MENU.md
Faktenbasis (außerhalb des Repos, nur lesen): F20-SAS-AUTHENTISIERUNG.md, F20-HANDY-HU-VERBINDUNG-FACTS.md,
iDriveNewFacts.md.

## Schritt 1 – Änderungen sicher übernehmen

1. Prüfe, dass der Arbeitsbaum sauber ist (git status). Lege einen Branch an, z. B. feature/bluetooth-capture.
   Keine ungesicherten lokalen Änderungen überschreiben; bei Konflikt nachfragen.
2. Kopiere den gelieferten Stand über das Repo, aber NICHT: bin/, obj/, TestResults/, .lab-logs/,
   .vs/, *.user, lokale Secrets oder Laborkonfiguration, die nur hier existiert.
3. Erzeuge `git status` und `git diff --stat` und fasse die Änderungen nach Bereichen zusammen.
   Erwartete Schwerpunkte:
   - src/iDriveSim.Hosting/Capture/*  (neu: BluetoothCapture, CaptureRun, CaptureTap, CaptureBridgeWriter,
     CaptureJournal(+Diagnosis), CaptureManifest, CaptureDiagnosticSink, BridgeDecoder*, BridgeEtchFields,
     HciRecorder, HciCaptureProcess, BlueZMonitorProgram, MonitorSnoopFile, HciAnalyzer*, HciProfile*,
     HciAvrcpMetadata, CaptureModels)
   - src/iDriveSim.Hosting/LabBtSessionCoordinator.cs (Tap vor PhoneBridgeEpochStream, SAS-Observe-Ereignis)
   - src/iDriveSim.Hosting/ServiceCollectionExtensions.cs (HuRuntime nutzt IDiagnosticEventSink aus DI)
   - src/iDriveSim.Web/Program.cs, Api/CaptureApi.cs, Api/CaptureLocalAccess.cs,
     wwwroot/{index.html,capture.js,debug.js,preview.css}
   - tests/iDriveSim.IntegrationTests/* (Capture-, HCI-, B3-, SAS-Tests), tests/iDriveSim.Web.Tests/*
     (CaptureApiTests, CaptureWorkflowTests, CaptureView.test.mjs)
   - README.md, docs/*
   Melde mir alles, was davon abweicht oder unerwartet gelöscht/überschrieben würde, bevor du committest.
4. Prüfe insbesondere, dass kein Pfad, keine IP und kein Hostname aus der anderen Umgebung fest im Code
   gelandet ist (Windows-Pfade, C:\Users\…). Der historische Default von BT_HOST_SSH in
   BlueZHostOptions.cs war schon vorher im Code; nicht ändern, aber für Tests immer explizit setzen.

## Schritt 2 – Offline verifizieren (Linux, ohne Hardware)

  dotnet restore iDriveSim.sln
  dotnet build iDriveSim.sln -c Release          # Ziel: 0 Warnungen, 0 Fehler
  dotnet test  iDriveSim.sln -c Release --no-build
  node --test tests/iDriveSim.Web.Tests/CaptureView.test.mjs

Referenz aus der Lieferumgebung: Release-Build ohne Warnungen; 310 .NET-Tests und 3 UI-Tests bestanden,
keine übersprungen. Die B3-Tests (BridgeDecoderB3Tests, B3MediaTests, CaptureSasEvidenceTests,
HciNative*EvidenceTests) brauchen das Archiv esp32.bt-analyzer-main.zip: entweder in einem übergeordneten
Ordner der Solution oder über IDRIVESIM_B3_ZIP=<pfad>. Ohne Archiv werden sie ÜBERSPRUNGEN – das ist dann
kein Bestanden-Nachweis; sag mir in dem Fall ausdrücklich, wie viele übersprungen wurden.
Unter Linux laufen zusätzlich Tests, die python3 für den Monitor-Helfer verwenden (BlueZMonitorProgramTests);
auf Windows waren diese nur eingeschränkt prüfbar. Fehler dort zuerst analysieren, nicht wegdeaktivieren.
Wenn alles grün ist: committen (Conventional Commits, eine Commit-Gruppe je Bereich), noch nicht pushen.

## Schritt 3 – Aufnahme im Labor ohne Handy (Rauchtest)

Ziel: Aufnahme starten/stoppen funktioniert, Rohdaten landen außerhalb von wwwroot, beide Quellen
melden ehrlich ihren Status.

  export IDRIVESIM_REAL_BT=1
  export BT_HOST_SSH=<ssh-ziel des BlueZ-Hosts oder "local">
  export BT_ADAPTER=<BDADDR des HU-Adapters, z. B. CSR 00:1A:7D:DA:71:02>
  export IDRIVESIM_CAPTURE_DIR=$HOME/idrivesim-captures     # nicht im Repo, nicht im Webroot
  dotnet run --project src/iDriveSim.Web -c Release --urls http://127.0.0.1:38304

Voraussetzungen auf dem BlueZ-Host prüfen (nur lesen, nichts installieren, keine Rechte ändern ohne mich):
python3 >= 3.7, Zugriff auf den HCI-Monitor-Socket (CAP_NET_RAW bzw. root), nichtinteraktives SSH mit
bekanntem Hostschlüssel. Fehlt etwas, sag mir genau was.

Im Browser http://127.0.0.1:38304 → Debug → Bluetooth-Aufzeichnung:
- Start → Status „recording“, HCI erst „starting“, dann „recording“ mit hciN und Uhrabgleich ±.
- Marker setzen, 30 s warten, Stop.
- Prüfen: Laufordner unter $IDRIVESIM_CAPTURE_DIR/<runId>/ mit manifest.json (finalized=true),
  events.jsonl, diagnose.md, raw/adapter.btsnoop. HCI-Status „stopped“; Bridge „waiting“ ist ohne
  Handy korrekt; Gesamtstatus deshalb „partial“.
- raw/adapter.btsnoop in Wireshark öffnen (Linktyp Linux Monitor): enthält nur den konfigurierten Adapter.
- Keine Bluetooth-Aktion durch die Aufnahme: kein Pairing, keine Verbindung, kein Neustart der Brücke.
Bei Abweichung: Status, Issue-Text und die ersten Zeilen von diagnose.md berichten.

## Schritt 4 – Abnahmelauf mit dem OnePlus (der eigentliche Test)

Ablauf genau so (siehe docs/BLUETOOTH-CAPTURE.md, „Reale Abnahme – noch offen“):
1. Aufnahme starten, BEVOR das Handy verbindet.
2. OnePlus mit „BMW 38304“ verbinden, AAIdrive öffnen. Marker „Verbindung angefordert“.
3. Zwei Titel am Handy wechseln (A → B → A), je ein Marker.
4. Beim ersten Flackern der AAIdrive-Anzeige sofort Marker „Flackern“.
5. Einen Menüpunkt in der HU-Vorschau genau einmal drücken, Marker „OK einmal“.
6. Mindestens 20 s nach PLAY weiter aufzeichnen (Audio erscheint im Feld erst nach ~11 s).
7. Handy trennen, Marker „getrennt“, dann Stop.

Danach diagnose.md auswerten und mir je Schicht berichten: letzter bestätigter Schritt und erste
Auffälligkeit, jeweils mit Zeit, Verbindung und Beleg (packet:N bzw. raw/…@offset+len):
- HCI: Verbindungsaufbau, Authentisierung/Verschlüsselung, Disconnect-Reason
- L2CAP/SDP/RFCOMM: Kanal 6 geöffnet? RFCOMM-DISC?
- BCL: INIT/Handshake, Watchdog-Intervall, Etch-OPEN/CLOSE-Zyklen
- SAS: pro Kanal Zertifikat → Challenge → Login → Ergebnis (accepted / exception mit Typ / unbeantwortet);
  zusätzlich lokales sas_verify_observed_*
- RHMI/AM/CDS/AV: getCapabilities-Größe, am_registerApp-Anzahl, rhmi_setData Modelle 444–447/458,
  onActionEvent/ackActionEvent zu meinem Druck
- AVRCP/AVDTP/A2DP/RTP/SBC: PLAY, AVDTP START, erste RTP-Pakete
Unterscheide strikt: „nicht beobachtet“, „Messpunkt fehlte“, „nicht dekodiert“. Keine Ursache behaupten,
die der Bericht nicht belegt. Bekannte Referenzwerte (B3-Feldlauf, NICHT Sollwerte): 176 Capabilities /
5306 B, 5 AM-Registrierungen, Spotify als RHMI-Quelle (Modell 444), SAS-Dialog median ~1,9 s.

Kernfrage für das bekannte Flackern: Bleibt der Bluetooth-/RFCOMM-Link stehen und öffnet nur Etch neu
(SAS-Neuanmeldung), oder gibt es einen echten Trennbeleg? Zeig mir dazu die Ereignisse ±3 s um den
Marker „Flackern“ aus events.jsonl (nur Metadaten).

## Schritt 5 – Ergebnis dokumentieren

- Neuen Bericht docs/lab-results-<datum>-oneplus-capture.md anlegen: Aufbau, Run-ID, Quellenstatus,
  Befunde je Schicht mit Belegen, offene Punkte. Rohdaten NICHT ins Repo (persönliche Daten,
  Authentisierungsmaterial); nur Run-ID, Größen und SHA-256 aus manifest.json zitieren.
- In docs/HANDYSTEUERUNG-TESTPLAN.md den Status des Capture-Abnahmelaufs nachtragen.
- Wenn ein Decoder etwas als unknown/undecoded meldet, das relevant aussieht: Ereignisname, Länge und
  Referenz notieren und mir als Vorschlag für eine Decoder-Erweiterung vorlegen – nicht raten.

## Regeln

- Rein passiv beobachten. Keine zusätzlichen Bluetooth-Sendungen, kein Pairing, keine Änderung an
  Authentisierung, Zertifikaten oder Signaturprüfung für Testzwecke. Keine Schlüssel/Signaturen/Passkeys
  in Chat, Logs oder Commits ausgeben.
- Keine Systemkonfiguration (BlueZ, Rechte, Pakete, Dienste) ändern, ohne mich vorher zu fragen und den
  genauen Befehl zu nennen.
- Nichts pushen oder deployen ohne meine Freigabe.
- Erfolg nur melden, wenn er gemessen wurde; Teilaufnahmen als solche benennen.
```

---

## Nächste sinnvolle Schritte (Kurzüberblick)

1. **Übernehmen und offline prüfen** (Schritt 1–2): Diff sichten, Build, alle Tests unter Linux inklusive der Python-Monitor-Tests und der B3-Archivtests.
2. **Rauchtest ohne Handy** (Schritt 3): bestätigt Adapterauflösung, Monitor-Rechte, Ablage außerhalb des Webroots und das Format der `.btsnoop`-Datei in Wireshark.
3. **OnePlus-Abnahmelauf** (Schritt 4): erster echter Nachweis, dass Rohlog und `diagnose.md` den Verbindungsaufbau, die SAS-Anmeldung, Menüdaten und Audio korrekt trennen – und Klärung, ob das AAIdrive-Flackern eine Etch-Neuanmeldung oder ein echter Linkabbruch ist.
4. **Danach:** Mit dem Befund die Handysteuerung nach `docs/HANDYSTEUERUNG-TESTPLAN.md` weiterverfolgen (eine Bedienaktion → Aktion, Quittung und Modellupdate in derselben Sitzung) und erst dann die F20-Probe mit eigenem PiDrive-Text planen.
