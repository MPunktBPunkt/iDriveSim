# Etch / SAS / CDS stub (lab)

Port of bt-analyzer `tools/bcl_etch_stub.py` stage **`f20_full`** into
`iDriveSim.Bcl.Etch.EtchSasStub`. Lab only — no RSA / PKCS7 verification.

## Behaviour

```
Phone OPEN(src=N, dest=4004)     → DATAACK(8) only
Phone DATA sas_certificate       → _result_sas_certificate {result[16]}
Phone DATA sas_login             → _result_sas_login VOID
Phone sas_permission             → _result_sas_permission "true"
Phone rhmi_getCapabilities       → small ID5/F20 capability map
Phone *_create                   → int handle (10, 11, …)
Phone cds_getPropertyAsync       → VOID + cds_onPropertyChangedEvent
Phone cds_addPropertyChanged…   → VOID (+ event if propertyName present)
Phone rhmi_setData / setProperty / initialize → VOID
Phone am_registerApp / addAppEventHandler    → VOID
Phone rhmi_checkResource         → false (until digests tracked)
Phone av_requestConnection       → VOID
```

Default CDS VIN: **`WBA1S51080V838304`** as JSON `{"VIN":"…"}` on `vehicle.VIN`.
Also stubbed: `vehicle.language` / `country` / `type`, `hmi.iDrive`.

Reply ports always **`(phone_src, 4004)`** — never `(4004, phone_src)`.
Challenge is non-zero (zeros ignored by phone). Type hashes must be **reply**
hashes (`0x9c6372b8` / `0xa6b0ffca` / `0xcd863443` / `0xae0d3d69`), not request hashes.

## Wire fixtures

| Frame | Wrapped length |
|-------|----------------|
| Challenge (16 B result) | 67 B |
| Login OK void | 44 B |
| Field caps | BCL plen 5306 (stub uses smaller map) |

## Smoke

```bash
PROFILE=etch bash scripts/smoke_rfcomm_bcl.sh   # TCP: cert→login→caps→CDS VIN→WD
```

Counters in listen log: `void=` / `cds=` on `etch_tx` lines.

## Still out of scope

- Field APP_AUTH / real cert chain
- Full 5306-B capabilities body / RHMI resource digest store
- Desk mode `(4004 → phone)`

Related: `BT-PARAMETERS.md` · bt-analyzer `GATE_APP_AUTH_ACCEPTANCE_20261118.md`.
