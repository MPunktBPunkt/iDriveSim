# Next tests (after DEADBEEF eligibility + Etch/SAS stub)

## 17.12.2026 – aktuelle Abnahme

1. Offline: [Golden Traces und Profilwahl](F20-FIELD-PARITY.md), danach
   `dotnet test iDriveSim.sln`. B3 bleibt ein eigener Cache-Hit-Test, kein
   Beleg für erfolgreiche Uploads am Fahrzeug.
2. BlueZ-Labor, noch offen: Standardkanal 6 prüfen, danach mit `BT_FALLBACK_10=1`
   die Bridge mit zusätzlichem `--fallback-10` starten. Der zweite Listener
   ist ein roher RFCOMM-Socket, kein zweiter SDP-Eintrag. Das Telefon entscheidet
   über den Verbindungsversuch. Beide Wege separat mit dem Laborclient prüfen.
3. Auf dem autorisierten BlueZ-Laborhost mit `btmon -i hciN` die RFCOMM-PN-
   Aushandlung und UIH-Längen je Richtung während der Capabilities-Antwort prüfen.
   Nur Kanal, Richtung, ausgehandelte Framegröße und Längenverteilung notieren,
   keine Payloads archivieren. Referenz HU→Phone 667, Phone→HU 666;
   eine beobachtete Paketlänge allein belegt keine MTU. BCL-DATA 5306 B
   einschließlich Etch ist eine andere Ebene. Ergebnis als LAB_MEASURED führen.

Ordered for the current MVP (BCL Active + WD + Etch/SAS lab stub).

Canonical BT numbers: [`BT-PARAMETERS.md`](BT-PARAMETERS.md) · stub: [`ETCH-SAS-STUB.md`](ETCH-SAS-STUB.md).

## P0 — Regression (every lab session)

1. **Eligibility hold (60 s)** — Alias/`btmgmt` name stay `BMW 38304`, CoD `0x340408`, zero flips; only one BMW alias on host adapters. ✅ solo 2026-11-20 (`scripts/lab_eligibility_hold.sh`)
2. **Green path** — OnePlus A2DP → force-stop MyBMW+AAIdrive → restart → expect INIT→HS→WD within ~15 s; UI green. Log: `/tmp/idrivesim-listen-home.log`. *(needs operator + phone)*  
   ✅ **CSR real phone 2026-11-20** — HU `00:1A:7D:DA:71:02` / `BMW 38304` / CoD `0x340408`; OnePlus SPP→INIT→HS→**BCL Active**→`auth=Authenticated`; AAIdrive UI green. Log: `/tmp/idrivesim-listen-csr7102.log`.
3. **Knock isolation** — Break HU alias/CoD → no BMW eligibility → restore → green again. ✅ solo 2026-11-20 (identity break + restore + btaz RFCOMM green). Real-phone knock-only flaps still need OnePlus.

**Solo runner:** `bash scripts/lab_solo_regression.sh` (unit + switch + TCP etch + eligibility + btaz RFCOMM).

## P1 — Stability

4. **Soak 10–15 min** — `wd_echo` monotonic, no unexpected `pipe_closed`; ESP `.131` `bootGen`/drops flat. ✅ solo 2026-11-20 btaz RFCOMM 600 s: `wd_echo=119`, `wd_misses=0`, `AUTHENTICATED` (`LAB_SOAK_20261120`)  
   ✅ **CSR OnePlus 3 min 2026-11-20** — `wd_echo` 77→149 (Δ72), `eof=0`, still `Authenticated` (`/tmp/idrivesim-csr7102-soak3m.json`).  
   ✅ **CSR OnePlus Observe 12 min 2026-11-21** — `wd_echo` 90→381 (Δ291), `eof=0`, end `Authenticated` ([`lab/csr7102-soak12m-20261121.json`](lab/csr7102-soak12m-20261121.json)). UI still flickers (re-login storm — not a soak fail).
5. **Adapter clarity** — Rename non-HU adapters (`BT-Analyzer-Phone` / PhoneUSB) so SDP/bond cannot target the wrong `BMW 38304`. ✅ iDriveSim mode: BMW only on `.87`; `.131`/USB = Phone (`lab_switch_to_idrivesim.sh`).  
   ✅ CSR session: sole BMW on `00:1A:7D:DA:71:02`; `.37:96` = `Lab-3796` (eligibility hold 60 s OK).
6. **CSR vs ESP A/B** — Same phone procedure on CSR dongle vs `7B:0A` ESP bridge; document which still knock-only. *(needs operator + phone; keep CSR off in solo mode)*  
   ✅ CSR side green (this session). ESP/`7B:0A` A/B still open.


## P2 — Etch / SAS / RHMI (stub landed)

**Lab smoke 2026-11-19:** `PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh` → OK
(`0x9c6372b8` → `0xa6b0ffca` → `0x19481364` → CDS `0xcd863443`+`0xae0d3d69` + WD echo).

7. **Etch visibility** — Capture OPEN 4004 + first DATA; expect `DATAACK(8)` only on OPEN, then `sas_certificate` → 16-B challenge reply on `(phone_src, 4004)`. ✅ TCP smoke · ✅ btaz RFCOMM 2026-11-20
8. **SAS login** — Phone TX `sas_login` → void `_result_sas_login`; UI may stay green without field APP_AUTH (lab). Log `Etch.LoginsSeen`. ✅ TCP smoke · ✅ btaz RFCOMM (`AUTHENTICATED`)
9. **CDS VIN** — `cds_getPropertyAsync(vehicle.VIN)` → void + `cds_onPropertyChangedEvent` with synthetic test VIN `WBATESTSIM0000001`. ✅ TCP smoke + unit tests · ✅ btaz RFCOMM CDS events
10. **RHMI smoke** — `rhmi_getCapabilities` → stub map; `*_create` handles; void acks for `setData` / `registerApp`. ✅ caps + voids in unit tests · ✅ btaz `RUNTIME_ACTIVE`
11. **Real phone** — OnePlus + MyBMW against `BMW 38304` / CoD `0x340408` on deploy adapter; watch `etch_tx` / `void=` / `cds=` beyond TCP / btaz phone. *(needs operator)*  
   ✅ **2026-11-20 CSR** — `void`/`cds`/`sas_login`/`rhmi_capabilities`/`handle_created` seen; WD live.  
   ✅ **2026-11-21 CSR Observe** — same green path; `verify=VALID` on real cert (see §14).
11b. **bt-analyzer phone → iDriveSim HU** — `scripts/lab_btaz_phone_rfcomm.sh` (PhoneUSB → `.87` ch6). ✅ 2026-11-20 `LAB_IDRIVESIM_PHONE_20261120`
11c. **AAIdrive media-app list → HU Media/Radio** — Phone list (Screen Mirroring/Spotify/YouTube/…) via `am_registerApp` / `rhmi_setData` → parse → `HuRuntime` catalog.  
   **Analysis 2026-11-20 / confirmed 2026-11-21:** `am_reg=0` / `setData=0`; traffic = SAS re-login storm + caps + CDS. Root cause: stub caps ~315 B vs FIELD ~5306 B → Etch CLOSE/re-OPEN every ~2–5 s → AAIdrive UI flickers. Not a pairing bug.  
   **Counters:** `AmRegisterAppSeen` / `RhmiSetDataSeen` / `app_hints=` on `etch_tx`; lab `AaidriveConnected` remains manual FIELD overlay.  
   **Write-ups:** [`lab-results-2026-11-20-csr-aaidrive.md`](lab-results-2026-11-20-csr-aaidrive.md) · [`lab-results-2026-11-21-csr-observe.md`](lab-results-2026-11-21-csr-observe.md).  
   **Done:** B3 `_result_rhmi_getCapabilities` (5306 B) is embedded; see item 18.
   **Field 2026-11-21 (bt-analyzer B3):** Gate B CLOSED on real F20 — live AAIdrive got past SAS into AM/RHMI (`am_registerApp`×5, `setData`×105, CDS props, music RHMI).  
   **Golden fixture landed:** [`fixtures/b3_gateb_20261121/`](../fixtures/b3_gateb_20261121/) + [`B3-GOLDEN-TRACE.md`](B3-GOLDEN-TRACE.md) (Trace/State/Behavioral + Handle-23 NP spine). Caps body import still open for lab AAIdrive stability.

## P2b — Observe / Verify (ported 2026-11-20)

Landed in BCL (unit-tested; lab default remains AcceptAny):

- `SasPad` — MD5(0x02000000) → XOR → MD5 (lab MyBMW vectors)
- `SasVerify` — PKCS#1 v1.5 DigestInfo-MD5 RSA-VERIFY (no private key)
- `SasAuthState` + `EvidenceSnapshot` (B3: challenge / sig / serial / auth / verify)
- Stub modes: `AcceptAny` | `Observe` | `Strict`

12. **Strict self-check** — unit: self-signed cert + SignHash → Strict AUTHENTICATED; bad sig → LOGIN_REJECTED. ✅
13. **Observe / Strict lab + event logs** — `LOG_DIR=… SAS_VERIFY=observe|strict` + `--log-dir` multi-file JSONL. ✅ 2026-11-20 matrix **6/6**:
    - TCP AcceptAny/Observe → `sas_login_ok_tx`
    - TCP Strict (unsigned fake-phone) → `sas_login_missing_cert_or_sig` / `MISSING_CERT_OR_SIG`
    - TCP Observe/Strict + `SAS_SIGNED=1` (`--sas-signed`) → `verify=VALID`, `AUTHENTICATED`, `rsa_ok=true`
    - RFCOMM Observe btaz → `verify=INVALID_NO_CERT` (lab phone cert blob), `sig_len=512`, still `AUTHENTICATED`
    Runner: `scripts/lab_sas_verify_matrix.sh`.
14. **Observe on real OnePlus** — capture `verify=` / `sas.jsonl` against MyBMW wire cert.  
   ✅ **2026-11-21 CSR** — `verify=VALID`, `rsa_ok=true`, TouchCommand APP_AUTH leaf signer; evidence [`lab/observe-oneplus-sas-login-valid-20261121.json`](lab/observe-oneplus-sas-login-valid-20261121.json).  
   ✅ **Field Gate B CLOSED same day** (bt-analyzer B3 on real F20) — lab Observe ≠ Field Accept; both now true for their scopes.

## P3 — B3 Golden Trace / Behavioral Sim

15. **Golden fixture regression** — `dotnet test tests/iDriveSim.Bcl.Tests --filter B3GoldenTrace` ✅  
16. **Behavioral NP spine** — setData 444–447 → events 660/661 ✅ unit  
17. **Resource cache hit** — seeded MD5 → `checkResource` true, no setResource ✅  
17b. **Dual-ESP Music NP Spine** — bt-analyzer `d4c1281` / `LAB_MUSIC_NP_SPINE_SEQ_DUAL_20261121T133709Z` **PASS** ✅  
    First fail `133537Z`: 92 KB `setResource` → RFCOMM timeout (**LAB FACT**, not F20).  
    Write-up: [`lab-results-2026-11-21-music-np-spine.md`](lab-results-2026-11-21-music-np-spine.md).

## P3b — Field PLAY anchor / Audio boundary (2026-11-22) — DO NOT SKIP

Field B3 E2E index (bt-analyzer):
[`F20_CONNECTED_MUSIC_END_TO_END_TIMELINE.md`](../../bt-analyzer/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/forensic/F20_CONNECTED_MUSIC_END_TO_END_TIMELINE.md)
· PLAY skim: [`PLAY_BOUNDARY_SKIM_20261122.md`](../../bt-analyzer/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/forensic/PLAY_BOUNDARY_SKIM_20261122.md)

**FACT (Field):** `av_playerStateChanged(PLAY)` @ **`P@0x000315a6`** (AV handle 1), after Action 336 → `av_create` → `requestConnection` → `connectionGranted`.  
**FACT:** Music UI (Handle 23 / Spotify / Halestorm) continues after PLAY.  
**NOT PROVEN:** audio transport / audible playback (operator: UI visible, no sound).

Lab implications (hints — implement when touching AV stub):

| # | Improvement |
|---|-------------|
| L1 | Stub AV sequence matching Field order after Action 336 (create → requestConnection → PLAY), **without** claiming audio | ✅ Music E2E SM v1 |
| L2 | Dual-plane lab logging: BCL/Etch JSONL **and** BlueZ A2DP transport state (reuse pattern from bt-analyzer `LAB_A2DP_BCL_CORR_*`) | OPEN |
| L3 | Current Music NP spine PASS is **UI-only** — missing AV PLAY is a known gap vs Field | ✅ control-plane PLAY + `AUDIO_TRANSPORT_UNKNOWN` |
| L4 | Do **not** prioritize Home Entry Object-ID or Track A→B ahead of closing the audio plane in the next field/lab music run | still locked |

17c. **AV PLAY behavioral stub** — Field-ordered `av_*` after Action 336; semantic golden + `MusicE2eBehavioralTests` ✅  
    Contract: [`F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md`](F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md).  
17d. **Dual-plane music lab** — when running NP spine / real phone music: record A2DP `Transport.State` alongside BCL (even if idle).  
17e. **Field dual-plane PLAY proof** — follow bt-analyzer [`NEXT_AUDIO_BOUNDARY_PROOF.md`](../../bt-analyzer/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/forensic/NEXT_AUDIO_BOUNDARY_PROOF.md): shared monotonic clock; T0…T6; prove first audio frame after PLAY **or** absence. Post-PLAY 4004 bulk ≠ audio.

Locked field priority: **P0 audio boundary → P1 name transport → P2 HU audible → P3 Track A→B → P4 Home Entry.**

## P4 — F20 Sufficiency (NEXT)

18. **Field caps import** — 5306-B / 176-flag map from B3 → default `listen` ✅ ([`FIELD-CAPS.md`](FIELD-CAPS.md))  
19. **Real phone vs Field caps** — expect `am_reg>0` / stable green (CSR OnePlus); log `caps=FieldB3`  
    **2026-11-21 PARTIAL:** BCL Active + ~70 KiB briefly, then `pipe_closed`; `am_reg=0`; AAIdrive not stable green.  
    Write-up: [`lab-results-20261121-oneplus-realbt.md`](lab-results-20261121-oneplus-realbt.md). Lab TCP phone PASS.  
19b. **Mobile Geräte → real Vollsession** — HU preview Press OnePlus triggers ACL + BCL listen in Web.  
    ```bash
    export IDRIVESIM_REAL_BT=1
    export BT_ADAPTER=00:1A:7D:DA:71:02   # BMW HU adapter on .108
    export IDRIVESIM_PEER_ONEPLUS=AA:BB:CC:DD:EE:FF   # or rely on bluetoothctl name match "OnePlus"
    # Phone bonded to BMW; AAIdrive running (opens SPP after ACL)
    dotnet run --project src/iDriveSim.Web -c Release --urls http://0.0.0.0:38304
    # UI: Mobile Geräte → OnePlus → wait for BCL Active → peer moves above Bekannte Geräte
    # /health shows realBt=true; without REAL_BT=1 the Nearby timer stub remains.
    ```
    Peers: [`fixtures/lab_peers.json`](../fixtures/lab_peers.json). Fail/timeout → all peers stay under Bekannte Geräte.  
19c. **Lab PiDrive AM register** — tcp-fake `bt_host_fake_phone --profile pidrive` → `am_registerApp(PiDrive)` + Music setData 444–447 → Media list + NP shell.  
    ✅ **2026-11-21 PASS** — [`lab-results-20261121-pidrive-am-register.md`](lab-results-20261121-pidrive-am-register.md).  
20. **One F20 Field probe** — minimal spine + synthetic `PiDrive` / `PiDrive Test` / `RHMI Field Probe`  
    Plan: [`F20-RHMI-SUFFICIENCY.md`](F20-RHMI-SUFFICIENCY.md). BT research **frozen** until this.  
21. **PiDrive own RHMI client** — only after sufficiency answer (lab AM entry now proven)

## Out of scope (post Gate B / Lab NP PASS)

- ~~Real F20 APP_AUTH accept~~ → **CLOSED** in bt-analyzer `FIELD_B3_GATEB_20261121T112446Z`
- ~~B3 semantic Music spine / golden expected~~ → **LAB CLOSED** (`fixtures/b3_gateb_20261121` + Dual-ESP PASS)
- Full 5306-B capabilities body — imported (176 keys); keep wire regression coverage
- Replacing phone AAIdrive with full phone-sim against real HU
- Standalone signer (no PKCS#12 unwrap); VIN→key rejected
- Further Bluetooth Classic / BCL / SAS crypto research (**frozen** pending P4)

## Cross-repo note

idrivesim reuses bt-analyzer SAS knowledge as **C# Observe/Verify** (pad + RSA-VERIFY +
AuthState), not as a submodule merge. Lab green-path still needs **no** private key.
hu-probe/pidrive use the same Control Plane as a **CDS oracle** for MSC GATE-01
(USB↔CDS U1) — separate from this stub.
