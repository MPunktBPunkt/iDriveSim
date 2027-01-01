# Änderungen 01.01.2027 — Basic 0.6.2b Fahrergrafik

Begleitend zu iDriveLab **0.6.2b** (`versionCode` 113): CDS-Formate für Kupplung/Gas, synthetische Fahrerprofil-Zustände A/B/C, `privacy-scan.sh` robuster.

- **`fixtures/bmw/f20-tunnel-20261216/cds_field.json`:** `driving.acceleratorPedal` und `driving.clutchPedal` nicht mehr redigiert (Quelle `session-20261216-080626`).
- **`fixtures/bmw/f20-hs/cds_idle_sport.json`:** Motor-/Öl-Temperatur als `temperature`-Objekt; `acceleration`, `brakeContact`, `clutchPedal` ergänzt.
- **`fixtures/bmw/synthetic/fahrer-{a,b,c}.json`:** SYNTHETIC CDS-Profile für Lab-Farbprüfung (m/s²).
- **`scripts/privacy-scan.sh`:** VIN-Erkennung ohne Subshell-Falle; `rg`/`exiftool` Pflicht; `--selftest`.

Bericht iDriveLab: [lab-results-20270101-basic-062b.md](https://github.com/idrivelab/idrivelab/blob/main/docs/lab-results/lab-results-20270101-basic-062b.md) (nach Push).