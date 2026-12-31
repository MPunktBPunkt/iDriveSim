# F20-Feldparität — iDriveSim näher am echten NBT

Stand: Dezember 2026. Ziel: **iDriveLab** kann am Simulator trainieren, was am **F20** passiert, ohne jedes Mal ins Auto zu fahren. Der Simulator bleibt absichtlich kein vollständiges PKI-Clone der HU — aber zentrale **Gate-B2**-Symptome (Zertifikat ablehnen, Rate-Limit, BCL, Capabilities) lassen sich einstellen.

Quellen: iDriveLab-Inbox `20261211-174846` … `175625`, B3 `FIELD_B3_GATEB_20261121T112446Z`, [F20-SAS-OBSERVED](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/F20-SAS-OBSERVED.md).

## Feldprofil ab 17.12.2026

PowerShell im Projektordner:

```powershell
$env:IDRIVESIM_PROFILE = 'f20-field'
$env:IDRIVESIM_TCP_ETCH_TUNNEL = '1'
dotnet run --project src/iDriveSim.Web
```

`lab` ist weiterhin Standard. Der Listener bleibt separat schaltbar (localhost 4004–4008,
Feldreferenz 4007). TCP führt rohes Etch, RFCOMM zusätzlich BCL mit Etch-Ziel 4004 und
Watchdog 5001. Beide verwenden `HuProfile` und `StubFactory`, aber getrennte Zustände
pro Verbindung. Das Feldprofil wählt B3-Caps, den [CDS-Katalog](FIELD-CDS.md),
Login-Pflicht, `Observe` (explizites `Strict` bleibt erhalten), standardmäßig
`observed` und Rate-Limit. Die bestehenden SAS-Policy-Schalter bleiben verfügbar.
Zertifikatsprüfung und Signaturverfahren sind unverändert. Das Modell bildet keine
BMW-Vertrauenskette nach; ein gültiger Fahrzeuglauf kann im Simulator abweichen.

### Was das Profil nachbildet

- **CAR_MEASURED**: `075256` und `080626` am 16.12. mit `vehicle-bmw` und
  `headUnit.evidence=OBSERVED` (abweichendes Decoder-Label nicht als Herkunft verwenden).
  Erster AM-Handle 1, RHMI 21, CDS 6 bzw. 9. Weitere Handles werden pro Dienst
  hochgezählt. Die große fortlaufende 64-Bit-ID beginnt synthetisch, nicht bei einer
  aus dem Auto übernommenen ID. Das Format war bereits vor dem Umbau `long`.
- **CAR_MEASURED**: `C-POST-RHMI-005/007` in `technology-audit`, A-2026-189:
  zwei eigene DESCRIPTIONs (4063/930 B) scheitern mit `setResource failed.`.
  `080345` dokumentiert den Cache-Miss und das erneute Create derselben App.
  `174135` vom 15.12. dokumentiert Initialize-Fehler 204 nach Upload-Fehler.
  AM kann trotz RHMI-Fehler erfolgreich sein; der App-Start ist eine Bedienaktion.
- **INFERENCE**: Ablehnung aller unbekannten Ressourcen, Zuordnung von 204 zum
  fehlgeschlagenen Handle und weitere Handle-Nummern sind Modellregeln.
  `fixtures/b3_gateb_20261121/expected/resource_checks.json` belegt 11 Treffer
  und keinen Upload, benennt aber nur die Musik-DESCRIPTION mit Hashes.
  Nur diese ist im Feldprofil als Treffer hinterlegt. Das ist kein Nachweis
  für eine Whitelist oder für eine erfolgreiche Übertragung der übrigen Ressourcen.
- **CAR_MEASURED**: B3 `bmw-bcl-bt-rfcomm-framing-2026-11-21` zeigt 4000 B
  Phone-Fragmente und 5306 B HU-DATA. **INFERENCE**: 5306 B als ausgehende
  Etch-Fragmentgröße verwenden. Größere Nachrichten werden verlustfrei geteilt;
  weder eingehende Frames noch TCP werden auf diese Größe begrenzt.
- **UNKNOWN**: HU-Timeout, allgemeine Reconnect-Regeln, exakte Pong-Bytes,
  automatische HMI-Callbacks und Ursache der Ressourcenablehnung.

### Optionale Zeitmodelle (nur `f20-field`, alle aus)

- `IDRIVESIM_TUNNEL_LATENCY=1`: Verzögerung je eindeutig zuordenbarem RPC
  aus `075256`, gerechnet ab Eingang des Leseblocks. Einzelsamples inklusive
  Transport sind keine HU-Latenzverteilung. Antworten behalten ihre Reihenfolge.
- `IDRIVESIM_WATCHDOG_RTT=1`: BCL-Echo mit ca. 159,5 ms zusätzlicher Verzögerung
  (`FIELD_P0_HOLD`, p50 End-to-End). Kein eigener Ping, kein Abschalten nach
  20 s. 2,5 s sind eine Sekundärangabe; 5/20 s betreffen BclCarLink
  (**CODE_DERIVED**, `EVID-BCLRF-2026-11-12-004`).
- `IDRIVESIM_CDS_PUSH_MS=1000`: Abo-Werte bei jedem gemeinsamen Tick erneut
  senden. `0` deaktiviert dies. Keine erfundenen Fahrverläufe, keine Zusage
  zur HU-Auswertung von `intervalLimit`. Einmallese erzeugt kein Abo.
- `IDRIVESIM_CDS_REPLAY=075256` oder `080626`: stattdessen [gemessene
  Zeitreihen](FIELD-CDS.md#gemessene-zeitreihen) für abonnierte Signale.

Für reproduzierbare Versuche lassen sich im Feldprofil die **ersten ausgegebenen**
Werte über `IDRIVESIM_AM_START`, `IDRIVESIM_RHMI_START`, `IDRIVESIM_CDS_START`
und `IDRIVESIM_MESSAGE_ID_START` vorgeben. Standard: 1, 21, 6 und 2⁵⁰+1.
Positive ganze Zahlen unter dem jeweiligen Maximalwert (`Int32`, für die
Nachrichten-ID `Int64`). Jede Verbindung zählt unabhängig. Abweichende Starts
sind Laboreinstellungen, keine neuen Claims. Replay wählt keine Handles für den Client.

### Sitzungsdiagnose

`BclSessionRunnerResult.Diagnostics` und das Ereignis `session_end` enthalten
den Transport-Endzustand und den letzten Stand von BCL, Etch, Authentication,
AM, RHMI, CDS und Watchdog. `BeforeEtchClose` zeigt bei explizitem Kanalabbau
zusätzlich den Stand vor dem letzten Etch-Close. Im TCP-Tunnel liefert
`TcpEtchTunnelConnection.RunAsync` die Diagnose und protokolliert sie beim
Beenden; BCL und Watchdog sind dort `NOT_APPLICABLE`. `EndReason` trennt
beispielsweise `EOF` von `CANCELLED` und `READY_STOP`.

Die Dienste schreiben ihre Zustände unabhängig fort. Pro Dienst wird die letzte
Transition einer noch offenen Quelle angezeigt, keine Liste aller Apps oder
Handles. So kann AM `REGISTERED` oder `START_SENT` melden, während RHMI
`RESOURCE_REJECTED` bleibt. `ResourceClaim` unterscheidet den modellierten
Reject (`F20-RHMI-003`) vom beobachteten Cache-Treffer (`F20-RHMI-002`).
Die Diagnose enthält weder Nutzdaten noch Client-Kennungen. `AUTHENTICATED`
beschreibt nur die Entscheidung des konfigurierten Simulators.

### Tunnel in der Web-Vorschau: App-Liste, App-Start, RHMI-Modell

Mit `IDRIVESIM_TCP_ETCH_TUNNEL=1` (Feld- oder Laborprofil) projiziert jede
Tunnelverbindung ihren Stand in die Vorschau (`origin = tcp-etch-tunnel`), sobald
das Telefon den ersten Handle angelegt hat. Ist zusätzlich `IDRIVESIM_REAL_BT=1`
gesetzt, bleibt Bluetooth maßgeblich; der Tunnel antwortet dann weiter, projiziert
aber nichts. Ohne Tunnel ändert sich am Laborstandard nichts.

1. Simulator wie oben starten, iDriveLab per `adb reverse` auf Port 4007 verbinden.
2. Nach `am_registerApp` erscheint die App in der Medienliste mit dem gesendeten
   Icon (`/api/phone-graphics/{id}`, Evidenz `AM am_registerApp`). Beim Ende der
   Verbindung verschwindet sie wieder.
3. App in der Vorschau anwählen: `TunnelPhoneControl` legt `am_onAppEvent`
   (`AM_APP_START`) in die Warteschlange der jüngsten Verbindung; geschrieben wird
   nur aus deren eigener Schleife. Ältere oder geschlossene Verbindungen und fremde
   Quellen erhalten nichts.
4. Debug-Tab, Karte **RHMI-Vorschau**: Zustand wählen, **PNG exportieren**.

Nachweisgrenzen:

- **CAR_MEASURED** (`F20-AM-002`): `075256` Ereignis 89 hat fünf Felder
  (Nachrichten-ID, `event` = `AM_APP_START`, `handle` 1, `appId`, `ident`).
  `fixtures/golden/f20-am-onappevent-075256.json` ist manuell redigiert und enthält
  nur Lab-Kennungen. `AppStartTests` vergleicht Feldmenge, Typcodes, Enum, Handle
  und Strings ohne Rücksicht auf die Reihenfolge, Bytes nur für die festen Felder;
  die Nachrichten-ID ist variabel. Ein App-Start einer Lab-App, keine Verallgemeinerung.
- **UNKNOWN**: Was der F20 nach dem App-Start anzeigt. Der Sprung der Vorschau in
  eine App-, YouTube- oder Audible-Ansicht ist Vorschauverhalten; die Diagnose
  vermerkt das, die allgemeine App-Hülle trägt die Evidenz `INFERENCE`.
- **CAR_MEASURED** (`F20-CAPS-001`): 800×480 und `BMW ID6L`; Bildgrößen aus den
  Aufnahmen: Icons 48×48 PNG, Cover 320×320, Playlist 65×51.
- **INFERENCE**: Das Vorschaubild. Es zeigt Zustände und Komponenten der
  empfangenen DESCRIPTION und bekannte `setData`-Texte als schematische Liste,
  ohne BMW-Optik. Layout, Schrift und Farben des F20 sind nicht gemessen; TEXTDB
  fehlt im Feldprofil, darum erscheinen unbekannte Texte als Text-ID (`#7`).
  Bilder werden 1:1 gezeichnet, unbekannte Formate und Bilder über 800×480 als
  Platzhalter mit Pixelmaß. Wasserzeichen „Modell, nicht F20-Layout“.
- Eine vom Simulator abgelehnte DESCRIPTION wird nur für dieses Modell geparst
  (`RhmiLayoutBook.RememberRejected`) und nie als HU-Menü übernommen. Die Ablehnung
  folgt der Modellregel `F20-RHMI-003` (INFERENCE). Am F20 gemessen ist nur die
  Ablehnung zweier bestimmter eigener DESCRIPTIONs (`F20-RHMI-001`, 4063 und 930 B);
  für jede andere DESCRIPTION ist das Verhalten des F20 nicht gemessen. Das Bild
  trägt dazu den Hinweis „Vom Simulator abgelehnt (Modellregel). Im Feldtest
  scheiterten bisher zwei eigene DESCRIPTIONs.“

`GET /api/rhmi/preview-model` liefert Status (`none`, `accepted`, `rejected`),
Displaygröße, Claim-IDs, registrierte Apps mit Icon-URL, Bildgrößen und die
Zustände. Keine Rohbytes, keine `ident`-Werte oder Handles; als Kennung nur die App-ID.
Die Herkunft steht maschinenlesbar in `evidence`:

| Feld | Evidenz | Bedeutung |
|------|---------|-----------|
| `structure` | `PHONE_INPUT` | Zustände und Komponenten aus der DESCRIPTION des Telefons |
| `texts` | `PHONE_INPUT` | Texte aus `rhmi_setData`; ohne Text bleibt `text` leer (Anzeige als Text-ID) |
| `geometry` | `CAR_MEASURED` | 800×480 und Bildgrößen (`F20-CAPS-001`) |
| `layout` | `MODEL` | Anordnung und Darstellung vom Simulator |
| `rejection` | `SIM_RULE` | Ablehnung nach `F20-RHMI-003`, zusätzlich pro App unter `apps[].rejection` |

DESCRIPTION und `setData` stammen vom Telefon, nicht aus dem Fahrzeug. Ein Abgleich
mit den beiden gemessenen DESCRIPTIONs ist nicht möglich, weil im Ledger nur ihre
Größen stehen; `CAR_MEASURED` für eine Ablehnung setzt manuell nachgetragene
Prüfsummen voraus.

### Evidenz, Abdeckung und spätere Messungen

Der [Evidence Ledger](../fixtures/evidence/f20-field-evidence.json) wird **manuell**
gepflegt. `schemaVersion` versioniert das Format. Für eine fachliche Änderung
neuen Claim anlegen, alte ID in `supersedes` nennen, Querverweise in `relatedClaims`
pflegen und widersprechende Belege erhalten. Alte Claims bleiben nachlesbar.
Referenzen in den Tests bei einer bewussten Ablösung ebenfalls prüfen. Die Tests
prüfen Pflichtfelder, IDs und Historie und schreiben nur den abgeleiteten Bericht
`tests/iDriveSim.Parity.Tests/bin/Debug/net8.0/f20-coverage.json` (bei Release
entsprechend `Release`). `protocols` enthält aktive Claims mit deklarierter
Implementierung, `comparisons` die einzelnen Vergleiche und `properties` 264
separate Simulatorabfragen ohne vorgegebene Kennung.

- `evidence`: `MEASURED` bedeutet Fahrzeugmessung, `INFERRED` Modellannahme
  oder Codeableitung, `UNKNOWN` keine Fahrzeugevidenz. Die genaue Klasse steht
  am Claim. `implementation`: `IMPLEMENTED` oder `NOT_IMPLEMENTED`.
- `comparison`: `MATCH` und `MISMATCH` betreffen nur den ausgewiesenen Vertrag.
  Bei CDS werden Kennung und Antwortklasse verglichen, nicht alle Rohwerte.
  105 Treffer, 75 `PARTIAL` wegen Redaktion, 84 `NOT_COMPARABLE` wegen offener
  Evidenz. Eine fehlende erwartete Antwort ist ein Fehler, auch bei Teilvergleich.
  `UNKNOWN` steht für ungeklärte Claims, `NOT_IMPLEMENTED` für belegte Lücken.
  Ein verlinkter Test allein ist kein Trace-Treffer. Abweichende Startbedingungen
  (CDS 9 in `080626` gegenüber Standard 6) sind gesondert ausgewiesen.

Neue Belege **nicht** als Testreferenz importieren. Zuerst Messbedingungen
und Einheiten prüfen. `python -B scripts/review_field_evidence.py beobachtungen.json`
liest eine JSON-Liste mit `claimId`, `evidenceClass: "CAR_MEASURED"`,
`sourceSession`, `scopeReviewed: true` und `observedValue` in derselben Struktur
wie der Claim. Nur redigierte Daten verwenden. Der Vergleich gibt ausschließlich
Claim-ID, Prüfhinweis und `MATCH` (gleiche Quelle und Werte), `SUPPORT` (neue
Quelle oder bestätigte Teilmenge), `CONTRADICT` (abweichendes gemeinsames Feld)
oder `EXTEND` (zusätzliche oder zuvor offene Beobachtung) aus. Listen werden
in Reihenfolge verglichen. Das ist ein Prüfhinweis, keine automatische
Widerlegung. Keine Änderung an Ledger, Golden Traces oder Tests.

### Reproduzierbare Offline-Abnahme

```powershell
python -B scripts/normalize_f20_trace.py ../../iDriveLab-main/iDriveLab-main/docs/examples
python -B scripts/import_idrivelab_cds_catalog.py
python -B scripts/export_cds_replay.py
python -B -m unittest discover -s scripts -p 'test_*.py'
dotnet test tests/iDriveSim.Parity.Tests
dotnet test iDriveSim.sln
```

Die drei Python-Befehle vergleichen standardmäßig nur. `--candidate` beim
Normalizer oder Katalogimport erzeugt separate Dateien in `artifacts/review/`
und überschreibt keine vorhandene Datei. `fixtures/golden/`: `075256` und
`080626` sind auf freigegebene Felder reduzierte
Ereignisfolgen, `080345` ist ein manuell aus dem Bericht abgeleiteter Vertrag
ohne Rohdaten oder Zeitangaben. Der Testclient sendet synthetische Requests an
den In-Memory-Responder. Die SAS-Testsequenz prüft nur die Nachrichtenform, ohne
echtes Authentifizierungsmaterial. Der Vergleich prüft korrelierte Antworten,
Reihenfolge je Dienst statt globaler Reihenfolge, Fehlertexte, Handles und letzte
CDS-Klasse je beobachtetem Namen. Fehlende Antworten am Mitschnittende sind
kein Negativbeweis. Keine zeitliche oder bytegenaue Gleichheit der gesamten Session.
Ein erfolgreicher Test ist **LAB_MEASURED**, keine erneute Feldmessung.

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

# RHMI Strenge (iDrive Basic ID5, siehe PLAN-BASIC-RHMI-PARITAET-20261225.md)
# f20-field: Action-Handler ohne actionId → HU_EXCEPTION (immer)
# Optional im lab-Profil:
# export IDRIVESIM_RHMI_STRICT_HANDLERS=1
# export IDRIVESIM_RHMI_STRICT_MODELS=1
# export IDRIVESIM_RHMI_STRICT_STATE=1   # f20-field default: shell setData MISSING in audioHmiState 11/16/18
# export IDRIVESIM_RHMI_SAS_LEAF=spotify   # default in f20-field; smartthings|lab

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