# F20-Feldparität — iDriveSim näher am echten NBT

Stand: Dezember 2026. Ziel: **iDriveLab** kann am Simulator trainieren, was am **F20** passiert, ohne jedes Mal ins Auto zu fahren. Der Simulator bleibt absichtlich kein vollständiges PKI-Clone der HU — aber zentrale **Gate-B2**-Symptome (Zertifikat ablehnen, Rate-Limit, BCL, Capabilities) lassen sich einstellen.

Quellen: iDriveLab-Inbox `20261211-174846` … `175625`, B3 `FIELD_B3_GATEB_20261121T112446Z`, [F20-SAS-OBSERVED](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/F20-SAS-OBSERVED.md).

---

## Kurz: Simulator vs. F20

| Verhalten | Lab-Default (AcceptAny) | F20-nah (empfohlen für SAS-Tuning) |
|-----------|-------------------------|-------------------------------------|
| `sas_certificate` | Immer 16-B-Challenge | `observed`: untrusted → reject; `authorized_wire`: nur 6774-B-/SHA-Klasse → Challenge |
| Wiederholtes identisches Cert | Wieder Challenge | *Too many login attempts.* |
| `sas_login` | Void OK | Observe: log RSA-VERIFY; Strict: nur bei VALID |
| RHMI Capabilities | Field B3 (~176 Keys) | Wie B3-Feld (Default in Listen-Modus) |
| Etch vor BCL-OPEN | Tolerant | `IDRIVESIM_STRICT_BCL=1` → Etch abgewiesen bis Phone-HS + OPEN 4004 |
| Menü/CDS ohne SAS | Oft möglich | Am F20 blockiert — iDriveLab UI sperrt Menü bis `AUTHENTICATED` |

**Wichtig:** Grünes SAS am Sim mit **AcceptAny** beweist **nicht** F20-Grün. Für Phase A (16-B-Challenge am Auto) braucht ihr entweder **autorisiertes** Material (B3/AAIdrive-Pfad) **oder** bewusst den **AcceptAny**-Modus nur für Protokoll/RHMI nach einem manuell erzwungenen Login.

---

## Empfohlene Umgebung (Research-Host / BlueZ-Bridge)

```bash
# SAS: F20-Zertifikatsgate + Rate-Limit wie Inbox 174846
export IDRIVESIM_F20_SAS_CERT_POLICY=observed   # alias: f20
# Rate-Limit ist mit observed standardmäßig AN; explizit:
export IDRIVESIM_F20_SAS_RATE_LIMIT=1

# BCL: Etch erst nach Phone-HANDSHAKE und OPEN 4004 (wie AAIdrive/iDriveLab 0.3.9+)
export IDRIVESIM_STRICT_BCL=1

# RHMI Music-Pfad (B3-Spine, optional abschalten: =0)
export IDRIVESIM_F20_MUSIC_SPINE=1

# Wie gehabt: Field-Capabilities, Real-BT-Bridge
export IDRIVESIM_REAL_BT=1
# … siehe bluez-host-bridge.md

# Optional: myBMW-Tunnel-Pfad (rohes Etch auf localhost, parallel zu RFCOMM)
export IDRIVESIM_TCP_ETCH_TUNNEL=1
# Telefon: scripts/adb-tunnel-reverse.sh
```

CLI-Äquivalent (TCP-Lab ohne BT):

```bash
dotnet run --project src/iDriveSim.Cli -- listen \
  --sas-verify Observe \
  --strict-bcl \
  --f20-music-spine
# Cert-Policy nur per Env: IDRIVESIM_F20_SAS_CERT_POLICY=observed
```

---

## SAS-Ablauf (Original = AAIdrive = iDriveLab)

Es gibt **keinen** separaten „Challenge anfordern“-RPC:

1. Phone: PKCS#7 vorbereiten (Kit: APP-P7B + OEM-Connection, OEM: `getCertificates` / Merge).
2. Phone → HU: **`sas_certificate`** (ein Etch-DATA auf Port 4004).
3. HU → Phone: **`_result_sas_certificate`** — entweder **16 Byte** oder **Exception-Text**.
4. Nur bei Challenge: OEM **`signChallenge`** → **`sas_login`**.

iDriveSim **AcceptAny** überspringt Schritt 3 PKI; **`observed`** nutzt `SasCertificateEvaluator` (PKIX ohne BMW-Trust-Store → typisch **UNTRUSTED** wie Lab-OEM-Bündel am F20).

### Rate-Limit (NEU, fixture-belegt)

Nach einer **Ablehnung** desselben PKCS#7 (SHA-256 des Cert-Blobs) liefert der Stub beim **zweiten** `sas_certificate` mit identischen Bytes:

`Too many login attempts.`

Fixtures:

- `fixtures/f20_sas/result_sas_certificate_rejected_20261211.etchbody.hex`
- `fixtures/f20_sas/result_sas_certificate_rate_limit_20261211.etchbody.hex`

Unit-Tests: `tests/iDriveSim.Bcl.Tests/F20SasCertTests.cs`.

---

## iDriveLab: was am Sim vs. am Auto zu erwarten ist

| `linkProfile` | Anmelden | Wire-Sweep |
|---------------|----------|------------|
| `idrivesim` (MAC `00:1A:7D:DA:71:02` / Alias BMW 38304) | **Ein** Cert-Versuch (`prepareCertificate`) | **Nein** |
| `vehicle-bmw` | Sweep / Kit-Merge / One-Shot | **Ja** (0.3.14+; Dedup + Rate-Stop in App) |

**Sim mit `observed`:** iDriveLab erhält wie am F20 **keine** Challenge für typisches OEM-Lab-PKCS#7 → `REJECTED`. Das ist **gewollt** für Fall-A-Training. Für grünen RHMI-Pfad am Sim weiterhin **`IDRIVESIM_F20_SAS_CERT_POLICY=off`** (AcceptAny).

**Feldtest Phase A:** `sas-app.p7b` deployen, `wire-one-shot.flag`, Cooldown — siehe [iDriveLab F20-SAS-APP-P7B](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/F20-SAS-APP-P7B.md).

---

## Sessions vergleichen (Inbox-Workflow)

1. iDriveLab-Session hochladen (`~/idrive-lab/inbox/`).
2. Paar wählen: `vehicle-bmw` + `idrivesim`, gleiche App-Version.
3. In `events.jsonl` vergleichen: `SAS_AUTH`-Steps, `_result_sas_certificate`, BCL `HANDSHAKE`/`OPEN`, Capabilities-Größe.

Details: [IDRIVELAB-SESSION-INBOX.md](IDRIVELAB-SESSION-INBOX.md).

Geplanter Sim-Ausbau (RHMI-Grafik, IMAGEDATA, localhost-Tunnel): [SIMULATION-IMPROVEMENT-PLAN.md](SIMULATION-IMPROVEMENT-PLAN.md).

---

## Tests (ohne Telefon)

```bash
./scripts/verify-idrivesim-f20-parity.sh
```

(iDriveLab-Repo: gleiches Skript mit `IDRIVESIM_ROOT` auf dieses Verzeichnis.)

---

## Was der Sim **nicht** abbildet

- BMW-interne Whitelist pro Remote-App-Paket (`lab.idrive.console` vs. AAIdrive).
- Exakte Etch-ID-Echos in Ablehnungsframes (Fixtures sind byte-genau für den Body, nicht jede msgId-Variante).
- Ignition/BT-Cooldown-Zeiten der HU.

Dafür bleibt **ein** kühler F20-Versuch mit neuem Credential die Referenz; der Sim verhindert regressives „immer grün“ beim Protokoll-Training.

---

## Verweise

- [ETCH-SAS-STUB.md](ETCH-SAS-STUB.md) — Modi AcceptAny / Observe / Strict
- [F20-SAS-AUTHENTISIERUNG.md](F20-SAS-AUTHENTISIERUNG.md) — Sequenz und Diagnose
- [BT-PARAMETERS.md](BT-PARAMETERS.md) — Ports, Hashes
- iDriveLab [SIMULATOR-TUNING-BACKLOG.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/SIMULATOR-TUNING-BACKLOG.md)