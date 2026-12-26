# TCP-Etch: Live-JPEG / M1 in `phoneSession` (26.12.2026)

**Kontext:** iDrive Basic **0.3.2** sendet `rhmi_setData` IMAGEDATA (z. B. Modell **456**) über **Pfad B** (`adb reverse` → `idrivesim-web` `127.0.0.1:4004–4008`).

## Änderung

`PhoneMenuProjection` dedupliziert Fortschritt nicht mehr nur über `RhmiSetDataSeen` allein, sondern zusätzlich über **`ImageDataSeen`** und **`LastLiveFrame`** (Modell-ID + Byte-Länge). Dadurch aktualisiert `/api/state` → `media.phoneSession` auch bei reinen Mirror-Frames ohne neue AM/Music-Zeilen.

`PhoneMediaSession` ergänzt (optional, JSON camelCase):

| Feld | Bedeutung |
|------|-----------|
| `liveMirrorModelId` | Letztes IMAGEDATA-Modell (z. B. **456**) |
| `liveMirrorBytes` | JPEG-Größe der letzten Live-Frame |

## Deploy

```bash
cd ~/projects/idrivesim
dotnet build src/iDriveSim.Web -c Release
systemctl --user restart idrivesim-web
```

## Verifikation (mit Basic 0.3.2)

Nach `fullscreen_send profile=standard_512_288` (Debug-RPC):

- `setDataCount >= 1`
- `liveMirrorModelId: 456`, `liveMirrorBytes` > 0

Siehe iDriveLab: [lab-results-20261226-basic-7t-idrivesim-032.md](https://github.com/MPunktBPunkt/iDriveLab/blob/main/docs/lab-results/lab-results-20261226-basic-7t-idrivesim-032.md).