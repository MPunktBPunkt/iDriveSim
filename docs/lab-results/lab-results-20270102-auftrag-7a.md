# Auftrag 7a — dynamische CDS (iDriveSim)

**Datum:** 2026-01-02 · **Basis:** `6c52f77` → `main`

## Kurzfassung

Lab-Profil: CDS-Werte und GPS folgen Szenarien und einem gemeinsamen Fahrmodell. Steuerung über Loopback-API (`GET/POST /api/lab/cds`, `POST /api/lab/cds/scenario`, `control`) und Web-Preview „Fahrzeug“. `f20-field` + Replay unverändert (409 auf Lab-POST).

## Tests (lokal)

| Fall | Ergebnis |
|------|----------|
| CdsLab (5× Parity) | PASS |
| privacy-scan | OK |

CI: siehe GitHub Actions nach Push.

## Desk / 7T

7T mit iDrive Basic 0.6.2k, Simulation **aus**, Szenario `stand`: Fahrerprofil/Navi manuell prüfen (Screenshots beim nächsten Lab-Termin).

## Route

`fixtures/bmw/synthetic/route-rostock.json` — Rostock-Innenstadt, © OpenStreetMap ODbL, einmalig Valhalla, im Betrieb offline.