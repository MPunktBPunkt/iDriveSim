# Source Repository Analysis — Phase 1

**Date:** 2026-11-18  
**Policy:** Sibling projects remain independent. No merge. Read-only analysis. Sensitive identifiers redacted.

Evidence status vocabulary (controlled): **FACT** · **MEASURED** · **INFERENCE** · **HYPOTHESIS** · **UNKNOWN**

---

## 1. `bt-analyzer` (`/home/martin/projects/bt-analyzer`)

| Aspect | Summary |
|--------|---------|
| Purpose | ESP VHCI HCI analyzer + Debian lab controller + BMW Connected BCL/Etch lab (Dummy HU) |
| Languages | Python 3 (tools/controller), C++ (firmware), JS/HTML (web), shell |
| Build | PlatformIO (firmware); Python unittest (host); systemd deploy units |
| Entry points | `controller.run` (:8081/:9751), `tools/bcl_framer.py`, `bcl_dummy_hu*.py`, `etch_codec.py`, HCI TCP bridge |
| Tests | Rich `tests/host/` (framer, dummy HU, SDP, field replay, etch, relay) |
| Fixtures | `docs/evidence/*` (btsnoop, btac, bcl.jsonl, SDP labs), RHMI XML under `tools/fixtures/` |
| License | **MIT** (project); vendored firmware `src/core` noted **GPL-3.0** |
| Reuse for MVP | BCL framing, F20 HS profile, Dummy HU SM concepts, evidence tags, sanitized field fixtures |
| Do not reuse | ESP firmware, lab IP topology, GPL core, misleading SAS_AUTHENTICATED paths |

**Open questions:** SELECTPROTO exact wire value per dump; RFCOMM initiator mode on target HU; MAX_PAYLOAD 4000 vs field PDUs >4000.

---

## 2. `hu-probe` (`/home/martin/projects/hu-probe`)

| Aspect | Summary |
|--------|---------|
| Purpose | ESP32-S3 HU USB measurement probe (MSC primary; Connected-App optional) |
| Languages | C++ (PlatformIO firmware), Python (collector/tools) |
| Build | PlatformIO; setuptools collector; Make host tests; GitHub Actions |
| Entry points | `firmware/src/main.cpp`, `hu-probe-collector`, lab AOA tools |
| Tests | BCL framer C++ host tests; collector pytest; field plan tools |
| Fixtures | `profiles/bmw_nbt_evo.json`, large `sessions/` JSONL corpus |
| License | **UNKNOWN** (no LICENSE file) |
| Reuse for MVP | Dual-plane epistemology; BCL types/framer concepts; G1–G4 gates; session JSONL schema ideas |
| Do not reuse | ESP gadget code, hardcoded LAN IPs, raw sessions without redaction, SppTransport stub as “done” |

**Open questions:** USB-AOA BCL parity with BT; SDP not in this repo; license for code reuse.

---

## 3. `technology-audit` (`/home/martin/projects/technology-audit`)

| Aspect | Summary |
|--------|---------|
| Purpose | Cross-project evidence KB (sheets, applications, audits, methods) |
| Languages | Markdown/YAML primary; small Python `ta-assist` |
| Structure | `technologies/`, `projects/`, `audits/`, `methods/`, `docs/` |
| Evidence model | FACT / MEASURED / INFERENCE / HYPOTHESIS / UNKNOWN (+ REJECTED kept) |
| License | **MIT** |
| Reuse for MVP | Claim language, BCL→Etch→SAS→RHMI layering, SCN map, Fake-HU boundaries |
| Do not reuse | Treating desk as field; publishing digests/certs; MSC claims as Connected FACT |

---

## Cross-cutting protocol findings (for MVP)

| Topic | Consensus from sources | Status |
|-------|------------------------|--------|
| BCL header | `cmd\|src\|dest\|dataLen` u16 BE + payload | FACT (desk code) |
| INIT | Hex4 `12 34 56 78` (not ASCII) | FACT desk / MEASURED field |
| HANDSHAKE payload | `version u16 \| instanceId u16 \| bufferSize u32` BE | FACT + MEASURED |
| F20 HS fingerprint | v=5, instanceId=14, bufferSize=0x4000 | MEASURED |
| Dest Etch / WD | 0x0FA4 / 0x1389 | MEASURED / desk FACT |
| DATAACK | `u32BE(8 + payload_len)` | MEASURED |
| SPP UUID | Generic `0x1101` (not proprietary BMW UUID) | FACT |
| F20 BCL SCN | Channel **6** (failover 10); ch.5 = iAP2 not BCL | MEASURED |
| Etch / SAS / RHMI | Post-BCL layers; auth is hard gate | MEASURED / OUT OF MVP FULL IMPL |
| Watchdog timing | Desk 5s/20s vs field ~ms RTT | MEASURED tension |

---

## Findings table

| Quelle | Fundstelle | Inhalt | Evidenzstatus | Für MVP relevant | Wiederverwendung |
|--------|------------|--------|---------------|------------------|------------------|
| bt-analyzer | `LICENSE` | MIT | FACT | ja | übernehmen (Hinweis) |
| bt-analyzer | `README` GPL note | firmware `src/core` GPL-3.0 | FACT | ja | nicht verwenden |
| bt-analyzer | `docs/EVIDENCE.md` | Evidence taxonomy | FACT | ja | adaptieren |
| bt-analyzer | `tools/bcl_framer.py` | 8-B header, INIT, MAX_PAYLOAD 4000 | FACT | ja | adaptieren (C#) |
| bt-analyzer | `tools/bcl_dummy_hu.py` | HS 5/14/0x4000; DATAACK; WD | FACT+MEASURED | ja | adaptieren |
| bt-analyzer | FIELD_DUMP `bcl.jsonl` | Field HS/INIT/SCN | MEASURED | ja | als Fixture exportieren (sanitized) |
| bt-analyzer | CAR_PARAMS / SDP | SPP ch.6 BCL; ch.5 vendor/iAP | MEASURED | ja | als Fixture exportieren |
| bt-analyzer | `etch_codec.py` / etch stub | Etch v3 / SAS stages | MEASURED/LAB | teilweise | nur dokumentarisch / Stub |
| bt-analyzer | Dummy SDP name | "BMW Connected" lab | FACT (lab) | ja | CONFIGURABLE + evidence tag |
| bt-analyzer | Channel 5 default dummy | Lab default ≠ F20 | FACT | nein als Default | nicht verwenden (als F20-Default) |
| bt-analyzer | TWO_MODE initiator doc | Phone vs HU client | UNKNOWN (F20) | ja | nur dokumentarisch |
| hu-probe | (root) | No LICENSE | UNKNOWN | ja | nicht blind kopieren |
| hu-probe | `docs/KONZEPT.md` | Dual-plane MSC vs Control | FACT | ja | übernehmen (Konzept) |
| hu-probe | BCL framer C++/docs | Same 8-B framing | FACT | ja | adaptieren |
| hu-probe | `SppTransport` | Stub only | FACT | ja (Gap) | Stub-Grenze dokumentieren |
| hu-probe | G1–G4 gates | Identity→Transport→SAS→RHMI | FACT (method) | ja | adaptieren |
| hu-probe | `profiles/bmw_nbt_evo.json` | MSC expectations | MEASURED | nein (MVP BT) | nur dokumentarisch |
| hu-probe | sessions MACs/IPs | Device identifiers in JSON | FACT | privacy | redacted export only |
| technology-audit | `LICENSE` | MIT | FACT | ja | übernehmen (Hinweis) |
| technology-audit | DOCUMENT-STANDARD | Epistemic model | FACT | ja | übernehmen |
| technology-audit | `technologies/bmw-bcl/SHEET.md` | Framing + cmds | FACT | ja | adaptieren |
| technology-audit | bmw-bcl-handshake app | INIT/HS/Knock layout | FACT+MEASURED | ja | adaptieren |
| technology-audit | bmw-bcl-rfcomm | SPP UUID; WD desk timing | FACT/INFERENCE | ja | adaptieren |
| technology-audit | F20 SCN 6/10 | Channel map | MEASURED | ja | übernehmen (Profil) |
| technology-audit | WD wire p50 ~159 ms | vs desk 5 s | MEASURED | ja | Timing-Profil markieren |
| technology-audit | SAS/RHMI sheets | Auth & UI gates | MEASURED | Stub only | Feature flags / NOT_IMPLEMENTED |
| technology-audit | Fake-HU `:4006` / f20_sim | Lab stub ≠ crypto | FACT | ja | Abgrenzung dokumentieren |
| technology-audit | USB-AOA BCL | Wire UNKNOWN | UNKNOWN | später | nicht blockieren |
| technology-audit | Proprietary SDP UUID claim | REJECTED → generic SPP | FACT | ja | keine erfundenen UUIDs |

---

## MVP takeaway

Build **iDriveSim** as a fourth project that **reimplements** BCL framing and HU session semantics in C# against evidence, with In-Memory first. Import only **sanitized fixtures** and **documented constants** (SCN 6, HS 5/14/0x4000, INIT hex4). Keep Etch/RHMI/AOA/MSC as stubs. Prefer MIT-licensed concepts from bt-analyzer/technology-audit; treat hu-probe code as reference-only until license clarified.
