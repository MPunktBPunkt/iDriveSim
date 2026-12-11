# Field CDS profile (F20 snapshot)

Stand: 11. Dezember 2026.

iDriveSim beantwortet `cds_getPropertyAsync` und `cds_addPropertyChangedEventHandler` mit einem **CDS-Profil**: pro Property-Name der wire-JSON-Text (`propertyValue`) und optional `ident`. Ohne Profil bleiben nur fünf Boot-Werte und Platzhalter `{ "…": 0 }`.

## Standardprofil

- Datei: `fixtures/bmw/f20-hs/cds_idle_sport.json`
- Quelle: AAIdrive-Screenshots unter `Pictures/aaidrive-fahrzeugdatenbericht-*.jpg` und `pictures-menu-catalog.md` (F20 idle, Sport, Dez 2026)
- **~50** Properties mit Feld-nahen Werten (Motor, Fahren, Sensoren, Klima, Fenster, Navigation-GPS, `hmi.graphicalContext`, Entertainment)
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

`propertyValue` ist der exakte JSON-Text der Head Unit. Fehlt `ident` in der Anfrage, nutzt der Stub den Eintrag im Profil, sonst den Katalog.

## Steuerung

| Weg | Wirkung |
|-----|---------|
| (Default) | Eingebettetes `cds_idle_sport.json` |
| `IDRIVESIM_CDS_PROFILE=/pfad/profil.json` | Web / Lab |
| `dotnet run --project src/iDriveSim.Cli -- listen --cds-profile /pfad/profil.json` | CLI listen |
| Konfiguration `CdsProfile` (ASP.NET) | Web |

## iDriveLab-Import

```bash
scripts/import_idrivelab_cds.py ~/idrive-lab/inbox/session-YYYYMMDD-HHMMSS \
  --base fixtures/bmw/f20-hs/cds_idle_sport.json \
  -o fixtures/bmw/f20-hs/cds_from_f20.json
```

Ohne `--simulator-only` werden nur Ereignisse mit `evidence` `OBSERVED` oder `UNVERIFIED` übernommen (F20-Mitschnitt). Für Simulator-Sessions `--simulator-only` setzen.

Siehe auch `docs/ideas/capabilities.md` (Schicht CDS vs. RHMI-Capabilities).