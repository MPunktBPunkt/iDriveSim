# Laborstand — OnePlus 12, 9. Dezember 2026

**Stand der Messung:** 21:21 CET (20:21:50Z). Die Sitzung lief zu diesem Zeitpunkt noch.  
**Log:** [`lab/2026-12-09-oneplus-status.txt`](lab/2026-12-09-oneplus-status.txt)  
**HU-Adapter:** `hci1` `00:1A:7D:DA:71:02` (CSR, `BMW 38304`), RFCOMM-Kanal 6  
**Handy:** OnePlus 12 `AC:C0:48:5E:CB:20`  
**Web:** `http://192.168.178.187:38304/`, `realBt=true`. Capture war nicht gestartet (`idle`).

Keine Zertifikate, Signaturen oder Schlüssel. Kein btsnoop, weil kein Capture-Lauf geschrieben wurde.

## Ergebnis

| Punkt | Gemessen |
|---|---|
| Bluetooth-ACL | `Connected: yes`, gepaart, gebunden, vertraut |
| Serielle Pipe seit 21:11:39 | offen, `piping` flap 2, danach kein `pipe_closed` |
| SAS | `Authenticated`, `verify=VALID`, dieselbe `sessionId` |
| `rhmi_getCapabilities`-Antworten | 141 und zuletzt etwa eine alle 4–5 s |
| `am_registerApp` | 0, `apps` leer |
| `rhmi_setData` / Musik | 0, kein Now Playing |
| Medienliste | Laborliste: FM, AM, CD, BT-Analyzer-Phone, OnePlus 12, Klang, Mobile Geräte verwalten, Menü anpassen |
| Spotify | nicht in der Liste |

AAIdrive wechselt grün/grau, und die App meldet, die Verbindung bleibe nicht bestehen. Das trifft die App-Sitzung. Die Bluetooth-Verbindung und die serielle Pipe waren bei der Messung oben. Die App bleibt in der Capability-Schleife und registriert keine App. Spotify erscheint deshalb nicht: eine Zeile entsteht erst aus `am_registerApp` oder aus einem Musik-`setData`. Im Feldmitschnitt war Spotify eine Musikquelle der App `me.hufman.androidautoidrive.music`, keine eigene Registrierung. Beide Nachrichten fehlen hier.

Die Eintragszahl der Capability-Antwort ist nicht geloggt. `capabilities` zählt Antworten, nicht Einträge. Der laufende Code verlangt das Feldprofil B3 (176 Einträge). Kann die Tabelle nicht geladen werden, verwendet der Code die kleine Labortabelle. Welcher von beiden Fällen diese Antworten waren, steht in diesem Log nicht.

## Erster Abschnitt am selben Abend

| Zeit (CET) | Ereignis |
|---|---|
| 18:38:18 | Brücke startet auf dem nicht vorhandenen Adapter `C8:C9:A3:CB:7B:0A` |
| 18:39:14 | Neustart auf `00:1A:7D:DA:71:02`. Direkter RFCOMM-Bind entfällt (Kanal 6 belegt, errno 98). SPP-Profil ist registriert. Web-TCP endet mit 0 Bytes und wird neu aufgebaut |
| 18:40:36 | OnePlus, Pipe flap 0 |
| 18:41:58 | `pipe_closed`, flap 1. `bluetoothd` danach errno 107. Kein HCI-Disconnect im Auszug |
| 18:42:10 | Pipe flap 1. Diagnose: `phone-menu-disconnected` |
| 18:44–18:50 | Projektionsupdates ohne Titel und ohne App-Namen |
| 18:50:34 | `pipe_closed`, flap 2. Danach kein neues SPP bis 21:11 |
| 18:51:34 | `phone-menu-idle`, Anzeige geleert |

`pipe_closed` nennt keine Seite und keine Bytezahl. Die Web-Konsole bleibt auf „BCL listen waiting“, weil die Brücke die HU-TCP-Verbindung über die Abbrüche hält.

## Was das Diagnose-Log enthält

`/api/diagnostics` hielt 10240 Ereignisse (`diag-0001` … `diag-10240`), davon 10155 `phone-menu-input`. Diese Zeilen haben kein `payloadSummary`. Seit der Pipe von 21:11:39 waren es 424 Projektionsupdates bei 141 Capability-Antworten. Der Rest sind weitere Wechsel im Projektionsstand auf derselben Sitzung. Ein Etch-CLOSE ist keine eigene Zeile. Die UI-Zeilen ab 21:15 sind Drehen und Drücken in der Vorschau.

## Offen

- Größe der live gesendeten Capability-Antwort.
- Ob das Handy den Etch-Kanal schließt oder nur `rhmi_getCapabilities` wiederholt.
- Welche Seite `pipe_closed` um 18:41:58 und 18:50:34 auslöst.
- Ein Capture-Lauf, der Bridge, HCI und die Sitzungszähler in einer Datei hat.
