# Etch / SAS / CDS stub (lab)

Port of bt-analyzer `tools/bcl_etch_stub.py` stage **`f20_full`** into
`iDriveSim.Bcl.Etch.EtchSasStub`. Lab default = **AcceptAny** (any cert; VOID login OK).

**Upstream crypto (2026-11-20, bt-analyzer):** real MyBMW wire formula is
`pad=MD5(0x02000000)` → XOR challenge → MD5 → RSA-4096 PKCS#1 v1.5 DigestInfo-MD5;
RSA-VERIFY 8/8 against TouchCommand APP_AUTH leaf. Canonical:
`esp32.bt-analyzer` `docs/analysis/SAS_STATUS_CRYPTO_CLOSED_20261120.md`.

**Field Gate B (2026-11-21):** real F20 accepted live AAIdrive/MyBMW APP_AUTH via B3
profile relay — then RHMI/AM/CDS/AV (Spotify/Halestorm in raw). Evidence:
`docs/evidence/FIELD_B3_GATEB_20261121T112446Z/`. Lab stub AcceptAny ≠ Field Gate B;
Field proves HU acceptance of *authorized* live credentials.

## Layers (reuse from bt-analyzer — not 1:1 merge)

| Layer | idrivesim | Mode |
|-------|-----------|------|
| Etch/RHMI/CDS state machine | `EtchSasStub` | Lab HU ✅ |
| Pad formula | `SasPad` | pure observe ✅ |
| RSA-VERIFY | `SasVerify` | Observe / Strict ✅ |
| AuthState FSM | `SasAuthState` on stub | HU mirror ✅ |
| B3 evidence fields | `EvidenceSnapshot()` + listen log | challenge / sig_len / verify / auth |
| Sign / PKCS#12 unwrap | — | **STOP** (standalone signer still OPEN; Field Gate B CLOSED) |

### Verify modes (`SasVerifyMode`)

| Mode | Behaviour |
|------|-----------|
| `AcceptAny` (default) | f20_full: accept any login → `AUTHENTICATED` |
| `Observe` | same accept, plus RSA-VERIFY logged (`LastVerify`) |
| `Strict` | VOID login OK only when verdict `VALID`; else `LOGIN_REJECTED` (no OK). Also rejects **expired / unparseable** certs before challenge. |
| `IDRIVESIM_SAS_CHALLENGE_HEX` | Fixed 16-byte challenge (32 hex digits). B3 first pair: `fixtures/b3_gateb_20261121/sas/first_challenge.hex`. Default: random per stub. |
| `IDRIVESIM_F20_SAS_CERT_POLICY=observed` | MEASURED F20 (Dec 2025): reject untrusted PKCS#7 with `_result_sas_certificate` **SecurityException** text `Certificate is invalid or expired.` (fixture `fixtures/f20_sas/`). Default `off`. |
| `IDRIVESIM_F20_SAS_CERT_POLICY=authorized_wire` | Challenge only for F20 Kit-merge class (**6774 B** and/or SHA `b512116d…`); B3 golden wire SHA `f8523ba8…` for lab replay; other blobs → F20 rejection. |
| `IDRIVESIM_ETCH_REQUIRE_SAS=1` | `rhmi_*` / `cds_*` / `am_*` before `sas_login` → `param handle is invalid.` (F20 tunnel-ping). Default off (tolerant lab). |
| `IDRIVESIM_F20_SAS_BLOCK_RELOGIN=1` | Second `sas_certificate` / `sas_login` while `AUTHENTICATED` → rate-limit / reject. Default on when `observed` or `authorized_wire`. |
| `IDRIVESIM_F20_SAS_RATE_LIMIT=1` | With **observed** (default on): second `sas_certificate` with **same** cert SHA → `Too many login attempts.` (fixture `result_sas_certificate_rate_limit_20261211`). Set `=0` to disable. |

Lab workflow vs. real car: [F20-FIELD-PARITY.md](F20-FIELD-PARITY.md).

HU needs the formula only to **check** foreign signatures. Client/standalone
signing is a separate product question and is not derived from the stub.

## Behaviour

```
Phone OPEN(src=N, dest=4004)     → DATAACK(8) only
Phone DATA sas_certificate       → _result_sas_certificate {result[16]}
Phone DATA sas_login             → _result_sas_login VOID  (or silent reject in Strict)
Phone sas_permission             → _result_sas_permission "true"
Phone rhmi_getCapabilities       → **Field B3 map** (~5306 B / 176 keys; `--lab-caps` = old 12-key stub)
Phone *_create                   → int handle (10, 11, …)
Phone cds_getPropertyAsync       → VOID + cds_onPropertyChangedEvent
Phone cds_addPropertyChanged…   → VOID (+ event if propertyName present)
Phone rhmi_setData / setProperty / initialize → VOID (+ Music state if Handle 23)
Phone am_registerApp / addAppEventHandler    → VOID
Phone rhmi_checkResource         → false (LabStub) / true if digest seeded (B3 MD5)
Phone rhmi_ackActionEvent / triggerEvent     → VOID (+ behavioural action/event bookkeeping)
Phone av_requestConnection       → VOID
```

### Simulator modes (post Gate B)

See [`B3-GOLDEN-TRACE.md`](B3-GOLDEN-TRACE.md). Default remains **`LabStub`**.
`BehavioralSim` / `StateReplay` seed the Music DESCRIPTION MD5 cache and Handle-23
registry from `fixtures/b3_gateb_20261121/`.

### Real-phone note — SAS re-login storm (2026-11-20 / 2026-11-21)

OnePlus AAIdrive against this stub: SAS login succeeds (`AcceptAny` or Observe
`verify=VALID`), then phone **CLOSE**s Etch and re-OPENs every ~2–5 s. UI
flickers green ↔ not-green. BCL/WD stay up. `am_registerApp` never appears.

**Cause:** lab caps map ≪ FIELD `_result_rhmi_getCapabilities` (**plen ≈ 5306**,
~149 flags). Not an eligibility/pairing failure. Fix = replay FIELD caps body
(see `NEXT_TESTS.md` §11c · `lab-results-2026-11-21-csr-observe.md`).

### AuthState (HU mirror of bt-analyzer)

`AUTH_IDLE` → `CertificateReceived` → `ChallengeSent` → `LoginReceived` →
`Authenticated` | `LoginRejected`

Phone-side names `CERTIFICATE_SENT` / `CHALLENGE_RECEIVED` / `LOGIN_SENT` map to
the HU receive/send counterparts above for evidence correlation.

Default CDS VIN: synthetic test VIN **`WBATESTSIM0000001`** as JSON `{"VIN":"…"}` on `vehicle.VIN`.
Also stubbed: `vehicle.language` / `country` / `type`, `hmi.iDrive`.

Reply ports always **`(phone_src, 4004)`** — never `(4004, phone_src)`.
Challenge is non-zero (zeros ignored by phone). Type hashes must be **reply**
hashes (`0x9c6372b8` / `0xa6b0ffca` / `0xcd863443` / `0xae0d3d69`), not request hashes.

## Wire fixtures / pad FACT

| Frame / field | Value |
|---------------|-------|
| Challenge (16 B result) wrapped | 67 B |
| Login OK void wrapped | 44 B |
| Pad u32 (APP_AUTH) | `0x02000000` (**not** X509 serial `0x0AA9`) |
| Pad16 | `f2dd0dedb2c260419ece4a9e03b2e828` |
| Lab challenge | `fc20723f7b6760d4ea97d4b2f4ad71ee` |
| Lab digest | `06fae79665b94ec3ccf5fa3fabd0e85e` |

## Smoke

```bash
PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh   # TCP: cert→login→caps→CDS VIN→WD
# Observe / Strict + multi-file event logs:
LOG_DIR=/tmp/idrivesim-events SAS_VERIFY=observe PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
LOG_DIR=/tmp/idrivesim-events SAS_VERIFY=strict  PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
# Signed VALID path (fake-phone PEM + PKCS#1 DigestInfo-MD5 Prehashed):
LOG_DIR=/tmp/idrivesim-events SAS_VERIFY=observe SAS_SIGNED=1 PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
LOG_DIR=/tmp/idrivesim-events SAS_VERIFY=strict  SAS_SIGNED=1 PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh
LOG_ROOT=/tmp/idrivesim-events bash scripts/lab_sas_verify_matrix.sh
# RFCOMM bt-analyzer phone:
SAS_VERIFY=observe LOG_DIR=/tmp/idrivesim-events bash scripts/lab_btaz_phone_rfcomm.sh
dotnet test tests/iDriveSim.Bcl.Tests            # includes SasPad / SasVerify / AuthState
```

### Event log layout (`--log-dir DIR`)

Each listen run creates `DIR/<runId>/`:

| File | Contents |
|------|----------|
| `meta.json` | run metadata (transport, sas mode, session) |
| `session.jsonl` | session_start / bcl_active / session_end |
| `transport.jsonl` | knock / state transitions |
| `bcl.jsonl` | rx/tx byte previews + frames |
| `etch.jsonl` | etch_tx counters (cert/login/caps/cds) |
| `sas.jsonl` | SAS FSM: challenge / login / verify / auth |

Line format (UTC ISO-8601): `{"ts":"2026-11-20T14:57:00.1234567Z","event":"sas_login_ok_tx","chal":"…","verify":"VALID",…}`

Counters in listen log: `void=` / `cds=` / `auth=` / `chal=` / `sig_len=` / `verify=` on `etch_tx`.

## Still out of scope (lab stub)

- ~~Field APP_AUTH / F20 credential accept (Gate B)~~ → **CLOSED** in bt-analyzer Field B3 2026-11-21 (not in this stub)
- ~~B3 Music NP spine / resource cache model~~ → **LAB CLOSED** (`RhmiBehavioralSimulator` + Dual-ESP PASS `d4c1281`)
- Full 5306-B capabilities body (**blocks stable lab AAIdrive**) — still to import from Field capture
- F20 own-RHMI sufficiency — **OPEN** ([`F20-RHMI-SUFFICIENCY.md`](F20-RHMI-SUFFICIENCY.md))
- Desk mode `(4004 → phone)`
- Standalone signer / PKCS#12 unwrap (**REJECTED** as next step)

## Lab evidence (CSR OnePlus)

| Date | Result | Artifact |
|------|--------|----------|
| 2026-11-20 | Green path + re-login storm; `am_reg=0` | [`lab-results-2026-11-20-csr-aaidrive.md`](lab-results-2026-11-20-csr-aaidrive.md) |
| 2026-11-21 | Observe `verify=VALID` on real cert; 12 min soak OK | [`lab-results-2026-11-21-csr-observe.md`](lab-results-2026-11-21-csr-observe.md) · [`lab/`](lab/) |

Related: `BT-PARAMETERS.md` · `NEXT_TESTS.md` · bt-analyzer
`SAS_STATUS_CRYPTO_CLOSED_20261120.md` · `GATE_APP_AUTH_ACCEPTANCE_20261118.md`.
