# UI Evidence — Picture Catalog

**Status:** FIELD catalog from `Pictures/` (inspected 2026-11-19; batch + Operator 2026-11-20)  
**Classification vocabulary (docs):** FACT · MEASURED · FIELD · INFERENCE · HYPOTHESIS · UNKNOWN  

> Note: Code enum `EvidenceStatus` includes `Field` (Phase 2). Docs FIELD ↔ photo-observed HU UI.

## Inventory

| # | File | Observed screen / state | Classification |
|---|------|-------------------------|---------------|
| 1 | `Pictures/media-radio-quellen-fm-pidrive.jpg` | Media/Radio Quellenliste (USB hu-probe) | FIELD |
| 2 | `Pictures/media-radio-geraete-und-menu.jpg` | Media/Radio Geräte- & Optionsliste | FIELD |
| 3 | `Pictures/media-radio-kommunikation.jpg` | Home-Kacheln Media/Radio + Kommunikation | FIELD |
| 4 | `Pictures/connecteddrive-mein-fahrzeug.jpg` | Home-Kacheln ConnectedDrive + Mein Fahrzeug | FIELD |
| 5 | `Pictures/mitteilungen-keine.jpg` | Home-Kachel Mitteilungen (leer) | FIELD |
| 6 | `Pictures/bluetooth-verbindung-wird-aufgbaut.jpg` | Bluetooth-Verbindungsdialog | FIELD |
| 7 | `Pictures/idrive-controller.jpg` | Physischer iDrive-Controller | FIELD |
| 8 | `Pictures/media-radio-quellen-gespeicherte-sender.jpg` | Quellen: Gespeicherte Sender + OnePlus/PiDrive | FIELD |
| 9 | `Pictures/media-radio-screen-mirroring-auswahl.jpg` | AAIdrive-Quellen (Screen Mirroring…YouTube) | FIELD |
| 10 | `Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg` | FM Now-Playing (ANTENNE) | FIELD |
| 11 | `Pictures/fm-senderliste-antenne-breakfast-at-tiffanys.jpg` | FM Senderliste | FIELD |
| 12 | `Pictures/kommunikation-kontakte-menue.jpg` | Kommunikation Root-Liste | FIELD |
| 13 | `Pictures/spotify-apps-menue.jpg` | Spotify linkes Textmenü (Apps…) | FIELD |
| 14 | `Pictures/spotify-suche-ausgewaehlt.jpg` | Spotify Icon-Rail + Now-Playing | FIELD |
| 15 | `Pictures/spotify-now-playing-tenacious-d-rize-of-the-fenix.jpg` | Spotify Now-Playing | FIELD |
| 16 | `Pictures/mobile-geraete-neues-geraet-verbinden.jpg` | Mobile Geräte / neues Gerät | FIELD |
| 17 | `Pictures/neues-geraet-hinweis-alle-trennen.jpg` | Hinweis beim Pairing | FIELD |

---

## 1. `media-radio-quellen-fm-pidrive.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Media/Radio — Quellenübersicht (Liste) |
| **Header** | Titel `Media/Radio`; Uhrzeit `8:17` |
| **Navigation** | Roter Chevron `<` am linken Rand (Back / Parent) |
| **Items (oben→unten)** | `Gespeicherte Sender` (Stern-Icon); `FM` (Radio-Icon, **rote Auswahl**, kleines rotes Häkchen = aktive Quelle); `AM`; `CD` (Disc-Icon); `hu-probe` (**USB-Icon**); `PiDrive` (BT+Note-Icon) |
| **Dynamisch** | Quellenliste inkl. USB-Label `hu-probe` und BT-Audio `PiDrive`; aktive Quelle markiert |
| **Controller** | Rotate ändert Auswahl; Press öffnet vermutlich Quelle (**INFERENCE**); Back → Parent |
| **Operator** | `hu-probe` = verbundenes USB-Gerät (Name vom Device); Icon = USB |
| **Offene Fragen** | Was öffnet „Gespeicherte Sender“ genau? |

**Classification:** FIELD (Liste + Labels + USB-Semantik). Detailverhalten der Einträge: INFERENCE/UNKNOWN.

---

## 2. `media-radio-geraete-und-menu.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Media/Radio — verbundene Geräte + Menüeinträge |
| **Header** | `Media/Radio`; Status `ANTENNE`; Zeit `8:17` |
| **Navigation** | Roter `<` links |
| **Items** | `OnePlus 12`, `iPhone`, `BT-Analyzer-Phone` (je BT+Musik-Icon); `Klang`; `Mobile Geräte verwalten`; `Menü anpassen` (**rote Auswahl**) |
| **Dynamisch** | Geräteliste aus paired/connected Peers; Lab-Namen (OnePlus 12, BT-Analyzer-Phone) |
| **Operator (idrivesim Lab)** | Vollständige relevante Liste: **FM, AM, CD, BT-Analyzer-Phone, OnePlus 12**, darunter **Klang, Mobile Geräte verwalten, Menü anpassen** (eine Media/Radio-Liste; Foto zeigt den Geräte-/Footer-Ausschnitt) |
| **Controller** | Rotate/Press; Back |
| **Offene Fragen** | Inhalt von Klang / Geräte verwalten / Menü anpassen? |

**Classification:** FIELD. Subscreen-Inhalte: UNKNOWN.

---

## 3. `media-radio-kommunikation.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Home / Hauptmenü — Tile-Carousel (Ausschnitt) |
| **Status** | `ANTENNE`, Zeit `8:16` |
| **Tiles** | **Media/Radio** (Auswahl, roter Header): Note-Icon; Artist `Bruce Springsteen`; Title `Streets Of Philad...` (truncated); Artwork-Platzhalter mit `POP` / Stern. **Kommunikation**: Telefon-Icon; großes Datum `19` / `November 2026` (kein aktiver Anruf) |
| **Navigation** | Roter `>` rechts; Teilansicht ConnectedDrive-Globus am rechten Rand |
| **Dynamisch** | Now-playing (Artist/Title/Artwork); Datum-Widget in Kommunikation |
| **Controller** | Left/Right oder Rotate für Kacheln (**INFERENCE** aus Chevrons + Controller-Foto); Press öffnet Tile (**INFERENCE**) |
| **Operator** | **MENU** → Kachelansicht mit Fokus auf **linke** Kachel (Media/Radio). L→R: Media/Radio, Kommunikation, ConnectedDrive, Mein Fahrzeug, Mitteilungen (Fotos stapeln die Paare) |
| **Offene Fragen** | Wann zeigt Kommunikation Datum vs. Anruf/BT? |

**Classification:** FIELD für sichtbare Tiles + Operator-Reihenfolge.

---

## 4. `connecteddrive-mein-fahrzeug.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Home-Carousel Ausschnitt |
| **Status** | `ANTENNE`, `8:17` |
| **Tiles** | **ConnectedDrive** (Auswahl, roter Header, Globus-Grafik). **Mein Fahrzeug**: Verbrauch `5.8 l/100 km`; Durchschnitt `59.6 km/h`; Fahrzeug-Render (silber, 1er-ähnlich) |
| **Navigation** | Rote `<` / `>` zwischen Kacheln |
| **Dynamisch** | Verbrauch, Durchschnittsgeschwindigkeit, ggf. Fahrzeugbild |
| **Offene Fragen** | ConnectedDrive-Detail nach Press? Weitere Fahrzeugwerte? |

**Classification:** FIELD. ConnectedDrive-Innenseiten: UNKNOWN.

---

## 5. `mitteilungen-keine.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Home-Kachel Mitteilungen |
| **Status** | `ANTENNE`, `8:17` |
| **Inhalt** | Roter Header mit Stapelsymbol + `Mitteilungen`; große `0`; Text `Keine Mitteilungen.` |
| **Navigation** | Roter `<` links |
| **Dynamisch** | Message-Count und Items (hier leer) |
| **Offene Fragen** | Aussehen bei count > 0? Push vs. Center? |

**Classification:** FIELD für Empty-State. Non-empty: UNKNOWN.

---

## 6. `bluetooth-verbindung-wird-aufgbaut.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Dialog / transitional: Bluetooth-Verbindung |
| **Header** | `Verbindung über Bluetooth`; Zeit `7:49` (andere Session-Uhrzeit als Media-Fotos) |
| **Body** | `Verbindung wird aufgebaut...` |
| **Actions** | Fokus-Button `Abbrechen` (rote Umrandung); Back-Chevron links in Kreis |
| **Controller** | Press auf Abbrechen; Back |
| **Offene Fragen** | Trigger (von Geräteliste Press?)? Timeout / Fehlerdialog? Erfolg → welcher Screen? |

**Classification:** FIELD. Übergangsgraph: INFERENCE/UNKNOWN.

---

## 7. `idrive-controller.jpg`

| Feld | Inhalt |
|------|--------|
| **Gegenstand** | Physischer iDrive-Controller (NBT-Evo-Generation) |
| **Buttons** | Oben: `MEDIA`, `MENU`, `COM`. Unten: `BACK`, `OPTION`. Beleuchtung orange/rot |
| **Drehsteller** | Drehen + Drücken; Gehäuse zeigt `<` / `>` (Tilt Left/Right) |
| **Ableitung** | ControllerAction-Set: Media, Menu, Com, Back, Option, Rotate±, Press, Left, Right |
| **Offene Fragen** | Long-Press belegt? Touch-Oberfläche des Knaufs genutzt? |

**Classification:** FIELD für beschriftete Tasten und Left/Right-Markierung. Long-Press: UNKNOWN.

---

## 8–9. AAIdrive Media-Quellen

### `media-radio-quellen-gespeicherte-sender.jpg`

Liste: Gespeicherte Sender (Auswahl) → FM (aktiv ✓) → AM → CD → OnePlus 12 → PiDrive. Status `ANTENNE`.

### `media-radio-screen-mirroring-auswahl.jpg`

Gescrollte Quellen mit AAIdrive: CD → OnePlus 12 → **Screen Mirroring** (Auswahl) → **Bluetooth** → **Spotify** → **YouTube**.  
**Operator:** Das ist die **Media/Radio-Liste an der echten HU**, sobald AAIdrive verbunden ist (nicht nur „Geräte verwalten“). Die vier AAIdrive-Apps erscheinen zusätzlich zu Radio/Peer.

**Lab:** `ControllerAction.AaidriveConnected` / `AaidriveDisconnected` wechselt den Katalog (`CreateAaidriveConnectedSources`) — Partial, bis RHMI die Liste treibt.

**Classification:** FIELD.

---

## 10–11. FM + BT Metadatenansicht

`fm-senderliste-antenne-breakfast-at-tiffanys.jpg`: **Press FM** → Liste mit **Artist** (oben), **Song** darunter, dann empfangbare Sender (`ANTENNE`, `ANTENNEV`, `Bayern 2`, `BAYERN 1`). Header `FM`. **FIELD** + Operator.

`fm-antenne-fergie-…`: alternate Now-Playing / Artwork-Ansicht (Header `FM`, Status `ANTENNE`). **FIELD.**

**Operator (2026-11-20):** Im Media/Radio-Menü startet **Press** auf ein Bluetooth-Gerät die **automatische Kopplung** durch die HU (wenn in der Nähe). Dialog `bluetooth-verbindung-wird-aufgbaut.jpg` („Verbindung wird aufgebaut…“ / Abbrechen). Danach Metadatenansicht mit **Gerätename** oben links (z. B. `BT-Analyzer-Phone`).

**Operator (2026-11-20):** Ist das Gerät **nicht verfügbar** oder die Kopplung **schlägt fehl**, springt das Menü **automatisch einen Punkt zurück** (zurück zur Media/Radio-Liste, Fokus bleibt auf dem Peer).

---

## 12. `kommunikation-kontakte-menue.jpg`

Header `Kommunikation`. Items: Kontakte (Auswahl), Letzte Anrufe, Nummer wählen, Mobile Geräte verwalten, BMW Assistance, BMW Nachrichten. Statuszeile kann `Spotify` zeigen (andere App aktiv im Hintergrund). **FIELD.**

**Operator:** Controller-Taste **COM** öffnet genau dieses Menü.

---

## 13–15. Spotify (eigene linke Menüleiste)

| Foto | Beobachtung |
|------|-------------|
| `spotify-apps-menue.jpg` | Linkes **Textmenü**: Apps (Auswahl), Durchsuchen, Aktuelle Wiedergabe, Aktionen, Zufallswiedergabe…, Zurück; Hintergrund Now-Playing Tenacious D |
| `spotify-suche-ausgewaehlt.jpg` / `spotify-now-playing-…` | Linke **Icon-Rail** + Now-Playing (Cover, Artist, Titel, Progress); Status `Spotify` |

**Classification:** FIELD. YouTube-Innenseite: nur Listeneintrag → UNKNOWN.

---

## 16–17. Pairing-Hinweise

`mobile-geraete-neues-geraet-verbinden.jpg` — **Mobile Geräte**: ganz oben **Neues Gerät verbinden**, darunter das **verbundene** Gerät (Foto: OnePlus 12 + Telefon/Musik/Screen-Icons), dann Abschnitt **Bekannte Geräte** (BT-Analyzer-Phone, PiDrive, iPhone). **FIELD.**

`neues-geraet-hinweis-alle-trennen.jpg` — Press auf Neues Gerät → Hinweis „alle Geräte getrennt“ / OK. Discovery danach: **Partial/UNKNOWN**.

---

## Aggregierte Observations

### Dynamische Inhalte (müssen aus HuState/Providern kommen)

- Media-Quellen inkl. lab-spezifischer Labels (`hu-probe` USB, `PiDrive` BT)
- AAIdrive-Overlay: Screen Mirroring, Bluetooth, Spotify, YouTube
- Aktive Quelle (Häkchen) ≠ nur Listenauswahl (roter Balken)
- BT-Gerätenamen / USB-Gerätenamen
- Now-playing Artist/Title/Artwork (Media-Tile + Spotify + FM)
- Spotify Subnav (Textmenü oder Icon-Rail)
- Fahrzeug Verbrauch / Ø-Geschwindigkeit
- Mitteilungen Count + Empty-Copy
- Statuszeile (`ANTENNE` / `Spotify`, Zeit)

### Nicht erfinden

Keine zusätzlichen BMW-Apps, Settings-Bäume, CarPlay/Android-Auto-Screens oder Map-UI ohne neue Evidence.

### Mapping Evidence → Code (später)

| Docs | Code heute | Empfehlung |
|------|------------|------------|
| FIELD | fehlt | `EvidenceStatus.Field` ergänzen oder Source-Konvention |
| FACT | `Fact` | beibehalten |
| MEASURED | `Measured` | beibehalten |
| INFERENCE | `Inference` | beibehalten |
| HYPOTHESIS | `Hypothesis` | beibehalten |
| UNKNOWN | `Unknown` | beibehalten |
