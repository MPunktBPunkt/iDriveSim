# Eigene PiDrive-Menüs testen

Voraussetzung: .NET 8 SDK. Beide Terminals im Verzeichnis von `iDriveSim.sln` öffnen. Dieser Versuch läuft auf dem eigenen Rechner und braucht weder Bluetooth noch eine BMW-Verbindung.

1. Im ersten PowerShell-Terminal die lokale HU starten:

   ```powershell
   $env:IDRIVESIM_REAL_BT = '0'
   dotnet run --project src/iDriveSim.Web -- --urls http://127.0.0.1:38304
   ```

2. Im zweiten Terminal die Menü-App starten:

   ```powershell
   dotnet run --project src/iDriveSim.MenuApp -- examples/pidrive-menu.json
   ```

3. [Die HU-Vorschau öffnen](http://127.0.0.1:38304/) → **MEDIA** → mit ↓ auf **PiDrive** → Enter → **Quellen** → Enter → **Webradio** → Enter. Oben auf dem HU-Bild steht „Webradio ausgewählt.“. Gleichzeitig protokolliert die separate App `activate pageId=sources itemId=webradio action=webradio`. Es wird kein Audio gestartet. ↓ erreicht **DAB**, aber nicht das deaktivierte **Bluetooth**. Esc führt zuerst auf **Quellen** im PiDrive-Hauptmenü, dann auf **PiDrive** in Media/Radio.
4. Die App mit Strg+C beenden: PiDrive verschwindet, die HU läuft weiter. Die JSON-Datei bearbeiten und nur die App neu starten. Für eine neue Auswahl etwa `{"id":"podcast","label":"Podcast","action":"podcast","status":"Podcast ausgewählt."}` an `items` der Seite `sources` anhängen. Keine HU-Codeänderung und kein neuer Build nötig.

## Menüdatei und Diagnose

- [`examples/pidrive-menu.json`](../examples/pidrive-menu.json) ist die vollständige Vorlage. `appId` identifiziert die Quelle, `rootPageId` die Startseite. Jede Seite hat `id`, `title` und `items`. Ein bedienbarer Eintrag hat entweder `targetPageId` (Seitenwechsel) oder `action` (Aktion protokollieren und `status`, andernfalls `label`, anzeigen). `enabled: false` sperrt den Eintrag. Gleiche Eintrags-IDs auf *unterschiedlichen* Seiten sind erlaubt; bei der Bedienung werden beide IDs übertragen.
- Vorab prüfen: `dotnet run --project src/iDriveSim.MenuApp -- --validate examples/pidrive-menu.json`. Fehler gehen mit Kontext an stderr und liefern einen Fehlercode. IDs: bis zu 128 ASCII-Zeichen, beginnend mit Buchstabe/Ziffer, danach auch Punkt, Bindestrich, Unterstrich. Texte: bis zu 256 Zeichen, einzeilig. Höchstens 128 Einträge pro Seite, maximal 64 KiB pro Nachricht.
- Im **Debug**-Tab oder unter `/api/diagnostics` gehören `controller-action` (HU), `lab-menu-input-sent`, `lab-menu-input-answered` und `lab-menu-screen` zusammen. `requestId` korreliert die App-Antwort mit der Bedienung. Die HU wartet höchstens zehn Sekunden auf eine Antwort; danach erscheint bei der nächsten Abfrage wieder Media/Radio. MEDIA, MENU und COM verlassen die App sofort. Verspätete Antworten öffnen sie nicht wieder.
- Eine lokale Menü-App kann zur gleichen Zeit registriert sein. Für einen anderen Port in Terminal 1 `--urls` ändern und in Terminal 2 die vollständige `ws://127.0.0.1:<Port>/api/lab/menu` hinter dem Dateinamen angeben.
- Automatischer Nachweis: `dotnet test tests/iDriveSim.IntegrationTests -c Release --filter FullyQualifiedName~LabMenuProcessTests`. Der Test startet beide Prozesse auf einem freien Port, bedient die normalen Vorschau-Commands und prüft App-Ausgabe, Bildschirm, Fokus, JSON-Erweiterung und Wiederanmeldung.

Der Kanal `lab.menu` ist ein Laborprotokoll. Die frei definierten Seiten sind weder ein Bluetooth-Test noch ein Nachweis, dass das Fahrzeug sie akzeptiert. Für vom Handy gemeldete Musikfelder siehe [Handy-Musik](PHONE-MENU.md); für den separaten Fahrzeugnachweis siehe [F20-Prüfstand](F20-RHMI-SUFFICIENCY.md).
