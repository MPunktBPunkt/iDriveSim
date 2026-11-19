# DEADBEEF knock without INIT — root cause & fix

**claim_level:** LAB FACT (2026-11-18 home session on `C8:C9:A3:CB:7B:0A`)  
**opens:** commit `a602793` (“Open issue: … only the 56-B DEADBEEF knock”)

## Symptom

Phone (MyBMW / AAIdrive on OnePlus) opens RFCOMM SCN 6 and sends only the
**56-byte Silent-HU knock** (`DEADBEEFDEAD…UUID…DEADBEEFBEEF`). No BCL
**INIT** (`12 34 56 78`). AAIdrive stays on the car icon with „!“.

Lab TCP fake-phone (`smoke_rfcomm_bcl.sh` → `:38307`) still reaches
`BclState Active` — so the HU BCL path is fine.

## Not the bug

| Layer | Status |
|-------|--------|
| Knock decode / consume | OK — must not parse `DEADBEEF` as BCL header |
| Handshake policy | OK — HS only after INIT (Dummy / f20 semantics) |
| Watchdog echo | OK once session is Active |
| Missing RHMI / Etch FSM | **Not** the reason for „!“ at this stage |

iDriveSim MVP correctly logs `knock_envelope_rx` and waits. Knock alone never
triggers HS (same as bt-analyzer DummyHu).

## Root cause

**BT eligibility gate on the phone**, not missing HU protocol:

The Connected / AAIdrive stack probes SPP with the knock envelope. If the peer
does not look like a usable BMW HU (name, CoD, SDP, A2DP session), it **never
sends INIT** and closes RFCOMM → `pipe_closed` / EOF after ~3–10 s.

Same probe seen against analyzer `f20_sim` on CSR when eligibility drifted.

## Fix (operator checklist)

On the **HU adapter** used by `listen --transport bluez` (today often
`C8:C9:A3:CB:7B:0A` / `hci2` on `.108`):

1. **Alias / local name** = `BMW 38304` (pin it; kill alias-flip loops)
2. **Class of Device** = `0x340408`
3. **SPP** registered on RFCOMM **channel 6** (bridge / profile)
4. Phone: **A2DP connected** to that BMW; HFP preferably off
5. **One** discoverable „BMW 38304“ — do not leave `hci1`/`hci2`/`hci3` all
   aliased identically (phone may hit the wrong controller)
6. Force-stop **MyBMW + AAIdrive**, then restart after A2DP is up

Expected wire after fix:

```text
ACL AUTH+ENCRYPT → RFCOMM ch6 → (optional knock) → INIT → HS v5/iid14
→ SELECTPROTO → OPEN 5001 (WD) → OPEN 4004 (Etch) → wd_echo…
→ AAIdrive UI green
```

Confirmed 2026-11-18 ~20:24 CET: green session, `BclState Active`, watchdog
echoing (`wd_echo≥10`). Earlier flaps were knock-only.

## VIN note

iDriveSim does **not** emit CDS `vehicle.VIN`. Any VIN in AAIdrive during a
pure-BCL listen is **phone cache**. Live VIN needs Etch/CDS (bt-analyzer stub
or future iDriveSim Etch).

## Related

- `docs/BT-PARAMETERS.md` — full F20 BT / BCL / SAS parameter table
- `docs/ETCH-SAS-STUB.md` — what happens after INIT (Etch MVP)
- `docs/bluez-host-bridge.md` — host bridge / ports
- bt-analyzer `docs/evidence/LAB_HOME_PREP_20261117.md` — same eligibility set
- bt-analyzer `LAB_HOME_SESSION_REPORT_20261117.md` — alias-flip root cause
- pidrive `HU-Technical-Facts.md` C-L10/C-L13/C-L14 — CoD ↔ INIT vs DEADBEEF
