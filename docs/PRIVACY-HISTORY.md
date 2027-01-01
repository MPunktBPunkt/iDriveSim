# Privacy — Git history cleanup (operator procedure)

The repository was briefly public. Sensitive values may still exist in **old commits** (including removed `Pictures/` files). Current `main` is scrubbed; history is not rewritten automatically.

## What was removed from the working tree

- GPS EXIF from `Pictures/` (orientation baked into pixels)
- Real vehicle VIN → synthetic `WBATESTSIM0000001` in fixtures and code
- Lab phone PINs from documentation (use `LAB_DEVICE_PIN` in the environment only)
- Bluetooth MAC / private IP placeholders in lab docs

## Cleaning history (Martin decides timing)

1. Rotate any credentials that ever appeared in the repo (device PIN, SIM PIN, SAS-related material kept locally).
2. Use `git filter-repo` or BFG to replace known literals and strip large certificate fixtures from history.
3. Force-push only after all collaborators agree; everyone must re-clone or reset.
4. Re-run `./scripts/privacy-scan.sh` on the rewritten history checkout.

**Do not force-push from CI or cloud agents.** This document is instructions only.

## Certificate fixture

`fixtures/b3_gateb_20261121/sas/first_sas_certificate_phone.etch.hex` contains app certificates. Keep a private copy outside Git for field SAS tests; tests skip when the file is absent.