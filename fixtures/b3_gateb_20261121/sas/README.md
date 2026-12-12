# B3 first SAS pair (Gate B)

Source: `FIELD_B3_GATEB_20261121T112446Z/raw/{phone_to_hu,hu_to_phone}.bin`

| Artifact | Offset | Role |
|----------|--------|------|
| `first_sas_certificate_phone.etch.hex` | `P@0xa2` | Phone → HU `sas_certificate` (DEADBEEF-wrapped Etch) |
| `first_result_sas_certificate_hu.etch.hex` | `H@0x6c` | HU → Phone `_result_sas_certificate` (16 B challenge) |
| `first_challenge.hex` | (from H@0x6c) | Challenge bytes only |

Replay in listen:

```bash
export IDRIVESIM_SAS_CHALLENGE_HEX="$(cat fixtures/b3_gateb_20261121/sas/first_challenge.hex)"
idrivesim listen --transport bluez
```

Send the same PKCS#7 as in `first_sas_certificate_phone.etch.hex`; the HU reply should match `first_result_sas_certificate_hu.etch.hex` when Etch `_messageId` / `_inReplyTo` align with the capture (iDriveSim test `B3SasFirstPairTests`).