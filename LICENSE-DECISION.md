# License Decision (pending)

**Status:** Not finalized  
**Date opened:** 2026-11-18

## Intent

Original `iDriveSim` code is expected to be released under a permissive open-source license aligned with sibling projects (**likely MIT**), once reuse boundaries are confirmed.

## Why no `LICENSE` file yet

1. `hu-probe` has **no LICENSE** — verbatim code from that tree must not be copied until clarified.  
2. Evidence fixtures may include protocol observations that need sanitization review before distribution claims.  
3. Operator has not yet confirmed the final SPDX identifier for this private repository.

## Interim rules

- Treat all original iDriveSim source as **All Rights Reserved** until a LICENSE is added.  
- Do not assume downstream redistribution rights.  
- Document third-party attributions in `docs/reuse-and-license-review.md`.  
- Prefer clean-room reimplementation of protocol rules from documented evidence.

## Resolution checklist

- [ ] Confirm MIT (or other) with repository owner  
- [ ] Ensure no GPL/unknown-licensed verbatim sources in tree  
- [ ] Add `LICENSE` with copyright holder  
- [ ] Remove or update this file
