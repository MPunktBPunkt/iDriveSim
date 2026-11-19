# UI Evidence — Picture Catalog

**Status:** FIELD catalog from `Pictures/` (opened and inspected 2026-11-19)  
**Classification vocabulary (docs):** FACT · MEASURED · FIELD · INFERENCE · HYPOTHESIS · UNKNOWN  

> Note: Existing code enum `EvidenceStatus` (`src/iDriveSim.Core/Evidence/EvidenceStatus.cs`) has Fact, Measured, Inference, Hypothesis, Unknown — **no `Field` yet**. Recommend adding `Field` (or mapping FIELD → Fact with Source=`Pictures/...`) in a later small Core change. Until then, docs use FIELD for photo-observed HU UI.

## Inventory

| # | File | Observed screen / state | Classification |
|---|------|-------------------------|---------------|
| 1 | `Pictures/media-radio-quellen-fm-pidrive.jpg` | Media/Radio Quellenliste | FIELD |
| 2 | `Pictures/media-radio-geraete-und-menu.jpg` | Media/Radio Geräte- & Optionsliste | FIELD |
| 3 | `Pictures/media-radio-kommunikation.jpg` | Home-Kacheln Media/Radio + Kommunikation | FIELD |
| 4 | `Pictures/connecteddrive-mein-fahrzeug.jpg` | Home-Kacheln ConnectedDrive + Mein Fahrzeug | FIELD |
| 5 | `Pictures/mitteilungen-keine.jpg` | Home-Kachel Mitteilungen (leer) | FIELD |
| 6 | `Pictures/bluetooth-verbindung-wird-aufgbaut.jpg` | Bluetooth-Verbindungsdialog | FIELD |
| 7 | `Pictures/idrive-controller.jpg` | Physischer iDrive-Controller | FIELD |

---

## 1. `media-radio-quellen-fm-pidrive.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Media/Radio — Quellenübersicht (Liste) |
| **Header** | Titel `Media/Radio`; Uhrzeit `8:17` |
| **Navigation** | Roter Chevron `<` am linken Rand (Back / Parent) |
| **Items (oben→unten)** | `Gespeicherte Sender` (Stern-Icon); `FM` (Radio-Icon, **rote Auswahl**, kleines rotes Häkchen = aktive Quelle); `AM`; `CD` (Disc-Icon); `hu-probe` (USB-Icon); `PiDrive` (BT+Note-Icon) |
| **Dynamisch** | Quellenliste inkl. USB-Label `hu-probe` und BT-Audio `PiDrive`; aktive Quelle markiert |
| **Controller** | Rotate ändert Auswahl; Press öffnet vermutlich Quelle (**INFERENCE**); Back → Parent |
| **Offene Fragen** | Was öffnet „Gespeicherte Sender“? FM-Player-Detail? Warum `hu-probe` statt generischem USB-Namen? |

**Classification:** FIELD (Liste + Labels). Detailverhalten der Einträge: INFERENCE/UNKNOWN.

---

## 2. `media-radio-geraete-und-menu.jpg`

| Feld | Inhalt |
|------|--------|
| **Screen** | Media/Radio — verbundene Geräte + Menüeinträge |
| **Header** | `Media/Radio`; Status `ANTENNE`; Zeit `8:17` |
| **Navigation** | Roter `<` links |
| **Items** | `OnePlus 12`, `iPhone`, `BT-Analyzer-Phone` (je BT+Musik-Icon); `Klang`; `Mobile Geräte verwalten`; `Menü anpassen` (**rote Auswahl**) |
| **Dynamisch** | Geräteliste aus paired/connected Peers; Lab-Namen (OnePlus 12, BT-Analyzer-Phone) |
| **Controller** | Rotate/Press; Back |
| **Offene Fragen** | Ist das dieselbe Hierarchieebene wie Quellen oder ein anderer Media-Subscreen? Inhalt von Klang / Geräte verwalten / Menü anpassen? |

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
| **Offene Fragen** | Vollständige Home-Tile-Reihenfolge? Wann zeigt Kommunikation Datum vs. Anruf/BT? |

**Classification:** FIELD für sichtbare Tiles. Home-Gesamtstruktur: INFERENCE/UNKNOWN.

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

## Aggregierte Observations

### Dynamische Inhalte (müssen aus HuState/Providern kommen)

- Media-Quellen inkl. lab-spezifischer Labels (`hu-probe`, `PiDrive`)
- Aktive Quelle (Häkchen) ≠ nur Listenauswahl (roter Balken)
- BT-Gerätenamen
- Now-playing Artist/Title/Artwork
- Fahrzeug Verbrauch / Ø-Geschwindigkeit
- Mitteilungen Count + Empty-Copy
- Statuszeile (`ANTENNE`, Zeit)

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
