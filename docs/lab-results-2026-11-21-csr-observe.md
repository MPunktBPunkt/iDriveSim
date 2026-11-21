# Lab results — 2026-11-21 CSR Observe + soak

**HU:** `00:1A:7D:DA:71:02` (`BMW 38304`, CoD `0x340408`)  
**Phone:** OnePlus 12 + MyBMW / AAIdrive  
**Mode:** `listen --sas-verify observe --log-dir …/events-csr7102-observe`  
**Evidence:** [`lab/observe-oneplus-sas-login-valid-20261121.json`](lab/observe-oneplus-sas-login-valid-20261121.json) · [`lab/csr7102-soak12m-20261121.json`](lab/csr7102-soak12m-20261121.json)

## Battery

| # | Test | Result |
|---|------|--------|
| 1 | `/tmp` disk recovery (listen crash-loop) | **OK** — event logs moved off tmpfs; listen restored |
| 2 | Green path after restore | **OK** — SPP→INIT→HS→BCL Active→`Authenticated` |
| 3 | SAS Observe on real OnePlus cert (P2b §14) | **OK** — `verify=VALID`, `rsa_ok=true`, signer `CN=a4a_app_BMWTouchCommand_Connection_00.00.10,…` |
| 4 | Soak 12 min (P1 §4) | **OK** — `wd_echo` 90→381 (Δ291), `eof=0`, end `Authenticated` |
| 5 | AAIdrive UI stability | **Flackern** — green ↔ not-green alle ~2–5 s |
| 6 | `am_registerApp` / media list | **Still 0** — `am_reg=0`, `setData=0` |

## SAS Observe (first real-phone VALID)

```
auth=Authenticated  verify=VALID  rsa_ok=true  sig_len=512
pad_source=APP_AUTH_CertificateType  serial_u32=33554432
signer=CN=a4a_app_BMWTouchCommand_Connection_00.00.10, OU=bmw-a4a-pki, …
```

Lab Observe proves pad + RSA-VERIFY match the wire cert; it does not by itself prove F20 APP_AUTH acceptance. **Same-day Field Gate B CLOSED** in bt-analyzer `FIELD_B3_GATEB_20261121T112446Z` (live AAIdrive on real F20).

## AAIdrive flicker = SAS re-login storm (not new)

Same pattern as [`lab-results-2026-11-20-csr-aaidrive.md`](lab-results-2026-11-20-csr-aaidrive.md):

1. Etch `OPEN` → SAS cert/challenge/login → **VALID / Authenticated** (UI green)
2. Stub `_result_rhmi_getCapabilities` ≈ **315 B / 12 keys** (FIELD ≈ **5306 B / ~149 flags**)
3. Phone Etch `CLOSE` → re-`OPEN` → new SAS → brief `ChallengeSent` (UI not green)

Cadence ~2–5 s; OPEN/CLOSE ≈ 1:1; BCL/WD stay up (hence soak OK). Re-pairing does **not** change this — root cause is the thin RHMI capabilities stub, not BT eligibility.

**Fix path:** capture FIELD 5306-B capabilities (RFCOMM relay Phone↔real HU) and replay as fixture. Expanding to bt-analyzer’s 21-key `F20_FULL` map is insufficient.

## Ops notes

- Keep event logs on disk (`docs` / home), not `/tmp` tmpfs — a full tmpfs crash-loops listen and leaves AAIdrive permanently not-green.
- Sole BMW alias on CSR `71:02`; CoD pin keeper recommended (A2DP can flip Class).
- Default CLI `BT_ADAPTER` is `.37:96`; for CSR set `BT_ADAPTER=00:1A:7D:DA:71:02` (bridge unit already points at CSR).
