# Etch / SAS stub (MVP)

Port of bt-analyzer `tools/bcl_etch_stub.py` stage **`f20_full`** into
`iDriveSim.Bcl.EtchSasStub`. Lab only — no RSA / PKCS7 verification.

## Behaviour

```
Phone OPEN(src=N, dest=4004)  → DATAACK(8) only
Phone DATA sas_certificate    → DATA(N,4004) _result_sas_certificate {result[16]}
Phone DATA sas_login          → DATA(N,4004) _result_sas_login VOID
Phone rhmi_getCapabilities    → DATA(N,4004) _result_rhmi_getCapabilities (small map)
Phone *_create                → DATA(N,4004) _result_* {result:int handle}
```

Reply ports always **`(phone_src, 4004)`** — never `(4004, phone_src)`.
Challenge is non-zero (zeros ignored by phone). Type hashes must be **reply**
hashes (`0x9c6372b8` / `0xa6b0ffca`), not request hashes.

## Wire fixtures (from Python stub)

| Frame | Wrapped length |
|-------|----------------|
| Challenge (16 B result) | 67 B |
| Login OK void | 44 B |
| Field caps | BCL plen 5306 (stub uses smaller map) |

## Out of scope (MVP)

- Field APP_AUTH / real cert chain
- Full 5306-B capabilities body
- CDS push / RHMI resources / setData SE-213
- Desk mode `(4004 → phone)`

Related: `BT-PARAMETERS.md` · bt-analyzer `GATE_APP_AUTH_ACCEPTANCE_20261118.md`.
