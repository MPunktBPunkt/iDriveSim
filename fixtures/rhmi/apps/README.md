# RHMI app fixtures (Connected Assets layout)

Wire uploads for iDriveLab and AAIdrive field apps. **No PKCS#7 / SAS secrets** in git — only public DESCRIPTION bytes or hashes.

| App | App id (typical) | DESCRIPTION | TEXTDB | IMAGEDB | Source session |
| --- | --- | --- | --- | --- | --- |
| Music (B3) | `me.hufman.androidautoidrive.music` | MD5 `e9e31c31110680e13b7a112a7d77eb55`, SHA-256 `8e1d0b21…`, 92 085 B | seeded hit (lab) | seeded hit (lab) | `fixtures/b3_gateb_20261121/` |
| Map | `me.hufman.androidautoidrive` | from `aaidrive-lab-20261214-150421/rhmi/map_*` on disk | same tree | same tree | Field inbox (Dec 2026) — copy locally |
| Screen mirror | `io.bimmergestalt.idriveconnectaddons.screenmirror` | labdbg / inbox | — | — | Inbox captures |
| iDriveLab minimal | `lab.idrive.console.rhmi` | MD5 `4a5f7cb8…`, SHA-256 `b7224f4f…`, 930 B | — | — | iDriveLab `rhmi_minimal_description.xml` |
| iDrive Basic minimal | `lab.idrive.basic.rhmi` | `basic-minimal/description.xml` (933 B, MD5 `615d1bed…`) | — | — | iDriveLab `app-basic` asset |

## Sim behaviour

- `rhmi_checkResource` / `rhmi_setResourceCached`: MD5 and SHA-256 digests in `MusicRhmiSpine` are pre-seeded (Field B3 caps profile).
- Unknown DESCRIPTION digest → miss → phone may upload; Sim parses XML into `RhmiLayoutBook`.
- IMAGEDATA wire fixtures: `fixtures/b3_gateb_20261121/rhmi/setdata_imagedata_h23_m454.bin`.

Copy full map/smartthings blobs from `~/idrive-lab/inbox/aaidrive-lab-20261214-150421/rhmi/` when refreshing; record size + SHA-256 here, not APP signing material.