# Reuse and License Review — Phase 1

**Date:** 2026-11-18  
**Goal:** Decide what may enter `iDriveSim` and how.

---

## Sibling license status

| Project | License file | Status | Notes |
|---------|--------------|--------|-------|
| bt-analyzer | `LICENSE` MIT © 2026 MPunktBPunkt | Clear | Firmware vendored `src/core` called out as GPL-3.0 — **exclude** from iDriveSim |
| hu-probe | **None** | **UNKNOWN** | Do not copy source verbatim; concepts/docs OK as reference |
| technology-audit | `LICENSE` MIT © 2026 MPunktBPunkt | Clear | Docs/sheets may be adapted with attribution |

---

## Candidate reuse decisions

| Item | Origin | License | Proposed form | Decision | Copyright / attribution |
|------|--------|---------|---------------|----------|-------------------------|
| Evidence taxonomy FACT/MEASURED/… | technology-audit / bt-analyzer docs | MIT | Shared Evidence model in Core | **adaptieren** | Credit siblings in README/docs |
| BCL 8-byte framing rules | bt-analyzer `bcl_framer.py`, hu-probe framer | MIT / UNKNOWN | Reimplement in C# `iDriveSim.Bcl` | **adaptieren** (rewrite) | Comment EvidenceSource; no blind copy of hu-probe C++ |
| INIT magic `12 34 56 78` | desk + field | n/a (protocol observation) | Constant + fixture | **als Fixture exportieren** | EvidenceStatus MEASURED/FACT |
| HS F20 profile 5/14/0x4000 | field dumps / docs | n/a | `profiles/bmw/nbt-evo/profile.yaml` | **als Fixture exportieren** | MEASURED |
| DATAACK = 8+len | bt-analyzer dummy / field | MIT concepts | BCL session logic | **adaptieren** | MEASURED |
| Dest 4004 / 5001 | desk+field | n/a | Profile + BCL labels | **adaptieren** | MEASURED |
| SPP UUID 0x1101 + SCN 6 | field / audit | n/a | SDP/profile config | **adaptieren** | MEASURED; mark CONFIGURABLE |
| Dummy SDP service name strings | lab | MIT | Profile `sdp.serviceName` | **adaptieren** | HYPOTHESIS/EXPERIMENTAL if not required by phone |
| Etch codec | bt-analyzer `etch_codec.py` | MIT | Stub interface only in MVP | **nur dokumentarisch referenzieren** | Full port = later ADR |
| SAS pad + RSA-VERIFY | bt-analyzer `sas_pad_crosscheck.py` / wire FACT | MIT | C# `SasPad` / `SasVerify` (observe-only) | **adaptieren** (rewrite) | No private keys / no PKCS#12 unwrap |
| RHMI XML fixtures | bt-analyzer tools/fixtures | MIT | Optional later fixture | **nicht verwenden** (MVP) | Post-MVP |
| Field bcl.jsonl / btsnoop | bt-analyzer evidence | MIT repo | Sanitized hex excerpts only | **als Fixture exportieren** | Redact BDADDR/PII |
| hu-probe sessions | hu-probe | UNKNOWN | Do not import raw | **nicht verwenden** | Privacy + license |
| ESP firmware / HCI bridge | bt-analyzer / hu-probe | MIT/GPL mix | Out of scope | **nicht verwenden** | |
| Lab IP maps / hostnames | various | n/a | Not committed | **nicht verwenden** | |
| Auth certs / digests / p7b | field/lab | sensitive | Never commit | **nicht verwenden** | Legal/security |

---

## Risks of direct copying

1. **GPL contamination** if esp-hub core is pulled into a MIT-intended tree.  
2. **UNKNOWN license** on hu-probe → copyright ambiguity for verbatim C++.  
3. **Over-claiming** if lab Dummy HU auth is copied without SIMULATED vs STRICT banners.  
4. **PII leakage** from field dumps (BDADDR, phone identifiers, paths).  
5. **Wrong defaults** (RFCOMM channel 5) if lab defaults are copied as F20 truth.

---

## iDriveSim license posture

License for **original** iDriveSim code is **not finalized** pending:

- Confirmation that all included third-party snippets are MIT-compatible or rewritten.  
- Operator preference (likely MIT to align with siblings).

Until then: use `LICENSE-DECISION.md` (no pretending a final `LICENSE` exists).

---

## Practical rule for contributors

1. Prefer **reimplementation** from documented wire rules + fixtures.  
2. Every protocol constant needs `EvidenceStatus` + `EvidenceSource`.  
3. Import fixtures only under `fixtures/sanitized/`.  
4. Cite sibling paths in docs; do not git-submodule-merge the three projects.
