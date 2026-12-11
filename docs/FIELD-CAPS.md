# Field RHMI Capabilities (B3 → listen)

```yaml
status: LANDED
source: FIELD_B3_GATEB_20261121T112446Z/raw/hu_to_phone.bin
fixture: fixtures/b3_gateb_20261121/rhmi/field_capabilities.json
wrapped_size_field: 5306
entries: 176 (123 × iva_*)
detail: docs/ideas/capabilities.md
capture_inbox: docs/IDRIVELAB-SESSION-INBOX.md
```

## Why

Lab stub returned ~12 keys / ~315 B. Real F20 returns ~176 flags / **5306 B**.
AAIdrive treats the small map as incomplete → Etch CLOSE → SAS re-login every
2–5 s → **never** reaches `am_registerApp` / `rhmi_setData`.

## Default

`idrivesim listen` now serves **Field B3 caps** (embedded + fixture JSON).
Also seeds Music DESCRIPTION MD5 so `checkResource` → true (avoids 92 KB
`setResource` RFCOMM timeout — LAB FACT).

```bash
# Field caps (default) — intended for real phone
dotnet run --project src/iDriveSim.Cli -c Release -- \
  listen --transport bluez --timeout 3600 --sas-verify observe

# Reproduce old storm
… listen --transport bluez --lab-caps
```

## Preview without phone

```bash
curl -X POST http://127.0.0.1:38304/api/runtime/b3-demo
```

Projects B3 AM apps (Google, Alexa, Bluetooth, YouTube, Screen Mirroring) +
Spotify Now Playing (Halestorm) into the HU Web UI.

## Mobile Geräte → real connect (optional)

With `IDRIVESIM_REAL_BT=1`, Web hosts BCL listen + ACL `bluetoothctl connect` when you
Press a known peer (OnePlus). Phone must open SPP after ACL; see NEXT_TESTS §19b.

## Epistemic

Serving Field caps bytes/map is **Field-derived lab behaviour**. It does not
prove every F20 flag is required — only that AAIdrive needs a Field-sized map
to proceed past discovery.
