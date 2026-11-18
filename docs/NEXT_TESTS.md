# Next tests (after DEADBEEF eligibility fix)

Ordered for the current MVP (BCL Active + WD; Etch/CDS/RHMI still thin).

## P0 — Regression (every lab session)

1. **Eligibility hold (60 s)** — Alias/`btmgmt` name stay `BMW 38304`, CoD `0x340408`, zero flips; only one BMW alias on host adapters.
2. **Green path** — OnePlus A2DP → force-stop MyBMW+AAIdrive → restart → expect INIT→HS→WD within ~15 s; UI green. Log: `/tmp/idrivesim-listen-home.log`.
3. **Knock isolation** — Confirm knock-only flaps (no INIT) when eligibility is intentionally broken (wrong alias or CoD), then restore → green again.

## P1 — Stability

4. **Soak 10–15 min** — `wd_echo` monotonic, no unexpected `pipe_closed`; ESP `.131` `bootGen`/drops flat.
5. **Adapter clarity** — Rename non-HU adapters (`BT-Analyzer-Phone` / `.87`) so SDP/bond cannot target the wrong `BMW 38304`.
6. **CSR vs ESP A/B** — Same phone procedure on CSR dongle vs `7B:0A` ESP bridge; document which still knock-only.

## P2 — Protocol beyond green

7. **Etch visibility** — Capture OPEN 4004 + first DATA; note what iDriveSim ACKs vs ignores (MVP stub).
8. **CDS VIN** — Either document „cache only“ or port `vehicle.VIN` stub from bt-analyzer `bcl_etch_stub.py` and verify AAIdrive Car Info updates live.
9. **RHMI smoke** — When Etch stub exists: `checkResource` / caps length vs field (~5306 B) — expect lab stub, not field auth.

## Out of scope until Etch/SAS

- Field cert / real F20 SAS login
- Replacing phone AAIdrive with full phone-sim against real HU
