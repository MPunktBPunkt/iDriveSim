# Field CDS profile (F20 snapshot)

Stand: 17. Dezember 2026.

iDriveSim beantwortet `cds_getPropertyAsync` und `cds_addPropertyChangedEventHandler` mit einem **CDS-Profil**: pro Property-Name der wire-JSON-Text (`propertyValue`) und optional `ident`. Ohne Profil bleiben nur fünf Boot-Werte und Platzhalter `{ "…": 0 }`.

## Feldprofil `IDRIVESIM_PROFILE=f20-field`

`fixtures/bmw/f20-tunnel-20261216/cds_field.json` ist separat eingebettet und wird
nicht mit Laborwerten oder `IDRIVESIM_CDS_PROFILE` gemischt. Vergleich vom
Projektordner: `python -B scripts/import_idrivelab_cds_catalog.py` (optional
`--examples PFAD` auf `iDriveLab/docs/examples`, `--candidate` für eine getrennte
Prüfkopie unter `artifacts/review/`). Der Import prüft die Kit-Namen
und Idents sowie das Fahrzeugprofil in `metadata.json`. Er übernimmt keine
Rohpakete, persönlichen Texte oder Positionen.

- **CAR_MEASURED**: 711 Callbacks aus `075256` und `080626`, 180 verschiedene
  RESPONSE-Namen (4 + 179 mit drei Überschneidungen). 117 VALUE, 36 ERROR,
  25 SENTINEL und 2 EMPTY. Unter ERROR fallen 31× 401, 4× 400 und ein
  verschachteltes `error`-Feld. Die Klassifizierung ist heuristisch.
- **UNKNOWN**: 84 der 264 Kit-Einträge ohne RESPONSE. `{}` ist hier eine
  synthetische Ersatzantwort, kein Befund über die Fahrzeugunterstützung.
  Außerhalb des Katalogs nur RPC-Bestätigung ohne erfundenes Ereignis.
- `propertyValue` ist der modellierte JSON-Text. 103 geprüfte Snapshots und
  zwei leere Antworten; 75 redigierte Beispiele werden als `{"redacted":true}`
  (VALUE) oder `{}` (SENTINEL) ersetzt. `modeling` unterscheidet sie von OPEN.
- `sourceSession`, `sourceContext`, `origin`, `evidence`, `meaning`, `valueClass`
  und `constancy` dokumentieren jeden Eintrag. Vollständige Werte vor Redaktion:
  20 Properties mit unterschiedlichen Werten, 48 unverändert in mehreren
  Zeitpunkten, 112 nur an einem Zeitpunkt. Kein Schluss auf dauerhafte Konstanz.
  Die separate Einmallese `074424` vom 17.12. (167 RESPONSE, `C-POST-CDS-004`)
  ist nicht in diesen Daten enthalten.

### Gemessene Zeitreihen

PowerShell, im Simulatorprojekt:

```powershell
$env:IDRIVESIM_PROFILE = 'f20-field'
$env:IDRIVESIM_TCP_ETCH_TUNNEL = '1'
$env:IDRIVESIM_CDS_PUSH_MS = '0'
$env:IDRIVESIM_CDS_REPLAY = '075256'
dotnet run --project src/iDriveSim.Web
```

In der App `driving.speedActual` abonnieren. In `075256` ist die erste
Geschwindigkeit ungleich null erst nach **52,466 s** aufgezeichnet. Keine
synthetische Beschleunigung in der Pause. Über beide Aufnahmen sind 110
verschiedene Geschwindigkeitswerte belegt.

- `075256`: 237 Callbacks in 209,972 s, davon 232 Geschwindigkeit und fünf
  Außentemperatur.
- `080626`: 20 Callbacks in 2,264 s. Zusätzlich Gang, Beschleunigung,
  Bremskontakt, Lenkrad, Drehzahl und Motortemperatur. Kein zusammenhängendes
  Fahrmodell, auch Sonderwerte bleiben unverändert.

Das erste Abo einer vorhandenen Spur startet die gemeinsame relative Uhr
dieser Verbindung. Abos erhalten nach der Bestätigung nur fällige Messpunkte,
kein zusätzliches Startbild. Spätere Abos erhalten keine Historie. Der
Schreibpfad prüft alle 10 ms die monotone Uhr und holt fällige Punkte in
Messreihenfolge nach, auch bei gleichen Zeitstempeln. Transport und
Betriebssystem können Zustellungen verzögern. Keine Echtzeitgarantie.

`cds_getPropertyAsync` startet die Uhr nicht. Vor Beginn liefert es den ersten
Wert der angefragten Spur, danach den letzten fälligen Wert oder nur die
Bestätigung, falls noch keiner vorliegt. Nach dem Ende kein automatischer
Neustart. Logout oder das Schließen der letzten abonnierten Quelle setzt die
Wiedergabe zurück. Andere Properties bleiben im statischen Feldkatalog und
werden nicht aus den Zeitreihen abgeleitet. Die beiden Aufnahmen werden
nicht verkettet. Zum Abschalten `Remove-Item Env:IDRIVESIM_CDS_REPLAY` und
neu starten. Gleichzeitiger synthetischer Push und Replay sind ausgeschlossen.

`python -B scripts/export_cds_replay.py` prüft beide eingebetteten Dateien
gegen die iDriveLab-Quellen. `--create` darf nur fehlende Replay-Dateien
anlegen. Exportiert werden nur geprüfte numerische Strukturen, Property-Name
und relativer Zeitversatz in Mikrosekunden; kein Rohpaket und keine absolute
Uhrzeit. [Abdeckung und Evidenzregeln](F20-FIELD-PARITY.md).

## Standardprofil `lab`

- Datei: `fixtures/bmw/f20-hs/cds_idle_sport.json`
- Quelle: AAIdrive-Screenshots unter `Pictures/aaidrive-fahrzeugdatenbericht-*.jpg` und `pictures-menu-catalog.md` (F20 idle, Sport, Dez 2026)
- **51** Properties mit feldnahen Werten (Motor, Fahren, Sensoren, Klima, Fenster, Navigation, `hmi.graphicalContext`, Entertainment)
- Ident-Katalog: `fixtures/bmw/f20-hs/cds_property_idents.json` (**265** Namen aus `docs/ideas/capabilities.md`)

Beide Dateien sind in `iDriveSim.Bcl` eingebettet; die Web-HU und der Lab-BT-Pfad laden sie standardmäßig.

## Schema `idrivesim-cds-profile` Version 1

```json
{
  "schema": "idrivesim-cds-profile",
  "schemaVersion": 1,
  "label": "f20-idle-sport-20261210",
  "source": "…",
  "properties": {
    "driving.speedActual": {
      "ident": "42",
      "propertyValue": "{\"speedActual\":0}"
    }
  }
}
```

`propertyValue` ist der JSON-Text der Simulation. Fehlt `ident` in der Anfrage, nutzt der Stub den Eintrag im Profil, sonst den Katalog.

## Steuerung im Laborprofil

| Weg | Wirkung |
|-----|---------|
| (Default) | Eingebettetes `cds_idle_sport.json` |
| `IDRIVESIM_CDS_PROFILE=/pfad/profil.json` | Web / Lab |
| `dotnet run --project src/iDriveSim.Cli -- listen --cds-profile /pfad/profil.json` | CLI listen |
| Konfiguration `CdsProfile` (ASP.NET) | Web |

## Älterer iDriveLab-Import für Laborprofile

```bash
scripts/import_idrivelab_cds.py ~/idrive-lab/inbox/session-YYYYMMDD-HHMMSS \
  --base fixtures/bmw/f20-hs/cds_idle_sport.json \
  -o fixtures/bmw/f20-hs/cds_from_f20.json
```

Ohne `--simulator-only` werden nur Ereignisse mit `evidence` `OBSERVED` oder `UNVERIFIED` übernommen (F20-Mitschnitt). Für Simulator-Sessions `--simulator-only` setzen.

Siehe auch `docs/ideas/capabilities.md` (Schicht CDS vs. RHMI-Capabilities).