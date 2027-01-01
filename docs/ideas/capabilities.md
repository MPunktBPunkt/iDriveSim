# Capabilities und Fahrzeugdaten

Stand: 10. Dezember 2026. Quelle der 176 Einträge ist der Feldmitschnitt B3 der F20, abgelegt in `fixtures/b3_gateb_20261121/rhmi/field_capabilities.json`. Die Namen der Fahrzeugwerte stammen aus `CDSProperty` von IDriveConnectKit, Stand der lokalen Kopie unter dem AAIdrive-Baum. Die Kommandos und Hashes sind die, die iDriveSim schon spricht (`EtchSasStub`, `EtchHashes`, [Bluetooth-Parameter](../BT-PARAMETERS.md)).

Die Zahl 176 ist die RHMI-Fähigkeitsliste. Sie sagt, welche Ausstattung und welche HMI-Merkmale diese Head Unit meldet. Sie ist nicht die Liste der laufenden Messwerte. Die Messwerte kommen danach über CDS, einen eigenen logischen Client. Das Telefon kennt dafür 266 Eigenschaftsnamen. Die F20 liefert einen Wert erst, wenn dieser Client ihn abfragt oder abonniert.

## Schichten bis zum Wert

Jede Etch-Verbindung wiederholt die Anmeldung. AAIdrive öffnet mehrere Clients hintereinander. Capabilities laufen auf dem RHMI-Client, Fahrzeugwerte auf dem CDS-Client. Im Labor vom 10. Dezember war der erste Client die App-Verwaltung, der nächste CDS.

| Schicht | Wo | Was dort liegt |
|---|---|---|
| Funk und Kopplung | Bluetooth ACL | Das Telefon ist mit dem Adapter der Head Unit gekoppelt. Der Kopplungs-Passkey ist nicht die SAS-Challenge. Im Labor heißt der simulierte Adapter `BMW 38304`, Class of Device `0x340408`. Ein falsches Profil beantwortet das Telefon nur mit 56 Byte `DEADBEEF` und beginnt kein `INIT`. |
| Dienstsuche | SDP | Serial Port Profile, UUID `00001101-0000-1000-8000-00805f9b34fb`. Am untersuchten F20 ist der erste SPP-Eintrag RFCOMM-Kanal 6. Kanal 5 ist iAP2 und gehört nicht zu diesem Weg. Ausweichkanal nach einem DM ist 10. |
| Strom | RFCOMM | Eine serielle Verbindung. Die MTU im Feld ist 667 Byte von der Head Unit zum Telefon und 666 Byte zurück. Größere Etch-Nachrichten, darunter das Zertifikat und die 5306 Byte Capabilities, gehen in BCL-Fragmenten. |
| Sitzungsrahmen | BCL | Nach `INIT` (`12 34 56 78`) folgt der Handshake Version 5, Instanz 14, Puffer `0x4000`, dann `SELECTPROTO` SP2 oder SP4. Ziel **5001** ist der Watchdog: Ping `13 37 13 37`, Echo mit vertauschten Ports, im Feld etwa alle 2,5 s. Ziel **4004** ist Etch. `OPEN` dorthin bleibt ohne Rumpf, die Quittung ist `DATAACK(8)`. Nutzdatenrahmen quittiert die Head Unit mit `DATAACK(8 + Länge)`. Antworten der Head Unit tragen die Ports `(Quelle des Telefons, 4004)`. |
| Aufrufe | Apache Etch auf 4004 | Eine Nachricht ist `DEADBEEF`, danach die Länge als 32-Bit big-endian, danach der Etch-Rumpf. Der Typ ist der SDBM-Hash von `de.bmw.idrive.BMWRemoting.` plus Methodenname, Startwert 5381. |
| Anmeldung | SAS auf demselben Client | `sas_certificate` legt das PKCS#7-Bündel vor. Die Head Unit antwortet mit 16 Byte Challenge. `sas_login` trägt die 512-Byte-Signatur. Erfolg ist die leere Void-Antwort. Erst danach nimmt dieser Client Capabilities oder CDS an. Der Ablauf steht in [F20-SAS-Authentisierung](../F20-SAS-AUTHENTISIERUNG.md). |
| Merkmale | `rhmi_getCapabilities` | Eine Zeichenketten-Map, 176 Schlüssel, gerahmt 5306 Byte. |
| Werte | `cds_create`, dann Get oder Abo | JSON-Text je Eigenschaft, adressiert über den numerischen `ident`. |

Audio über A2DP und Telefonie über HFP laufen neben diesem Strom. Sie tragen keine Capabilities und keine CDS-Werte.

## RHMI-Capabilities, die 176

### Aufruf

Der RHMI-Client sendet nach bestandener SAS-Anmeldung einen Aufruf ohne Argumente.

| Richtung | Methode | Hash |
|---|---|---|
| Telefon → Head Unit | `rhmi_getCapabilities` | `0x06688121` |
| Head Unit → Telefon | `_result_rhmi_getCapabilities` | `0x19481364` |

Der Rückgabewert ist eine Map aus Zeichenketten. Schlüssel und Wert sind beide Text, auch wenn der Wert `true`, `false` oder eine Zahl ist. iDriveSim kodiert das mit `EncodeStringMap` in `BuildRhmiCapabilitiesPayload`. Es gibt keinen zweiten Aufruf und kein Abo. Die Map gilt für die Lebensdauer dieses Clients.

Eine kurze Map von etwa 12 Schlüsseln und 315 Byte behandelt AAIdrive als unvollständig, schließt den Etch-Kanal und meldet sich alle zwei bis fünf Sekunden neu an. Dann kommen weder `am_registerApp` noch Fahrzeugwerte. Die Feldmap mit 176 Schlüsseln und 5306 Byte beendet diese Schleife. iDriveSim liefert sie standardmäßig aus `FieldCapabilities`. `--lab-caps` stellt die kurze Map wieder her.

Die Datei und die kurze Einordnung liegen in [Field RHMI Capabilities](../FIELD-CAPS.md).

### Identität dieser F20

Zwölf Einträge sind keine Ja/Nein-Flags. Sie beschreiben das Gerät aus dem Mitschnitt B3.

| Schlüssel | Wert |
| --- | --- |
| vehicle.productline | lk |
| hmi.display-height | 480 |
| hmi.display-width | 800 |
| hmi.version | EntryEvo_ID5_2111_Release ID5_2111-540-2142A Build 24 - Rev:bb42ed0 2021-10-14 11:52:20 |
| hmi.role | HU |
| vehicle.country | Deutschland |
| hmi.type | BMW ID6L |
| type_steering | left |
| vehicle.productiondate | 07.17 |
| vehicle.bordnet | pl7 |
| vehicle.type | F20 |
| panoramic_roof | not_active |

### Gesetzte Merkmale

28 Einträge stehen auf `true`. Sie sind die Ausstattung, die diese Head Unit für sich beansprucht.

| Schlüssel |
| --- |
| alignment-right |
| inbox |
| iva_A4A_FOR_ANDROID |
| iva_ADDRESSBOOK |
| iva_CDMM_BLUETOOTH_AUDIO |
| iva_ENT_BTAS_IAP |
| iva_ENT_CD_SINGLE |
| iva_ENT_DVD_RSE |
| iva_ENT_GLOBAL_GRAPHIC |
| iva_ENT_GRACENOTE_MLT |
| iva_ENT_HUDRIVE_INSTALLED |
| iva_ENT_IAP_BLUETOOTH_COVERART |
| iva_ENT_RADIO_AM |
| iva_ENT_RADIO_RDS |
| iva_ENT_SDARS_ALBUM_ART |
| iva_ENT_SDARS_ALBUM_COVER |
| iva_ENT_TP |
| iva_ENT_USB_AUDIO_FIRST |
| iva_ENT_USB_COVER_ART_IPOD |
| iva_ENT_USB_COVER_ART_USB |
| iva_NAVI_SHOW_GEOCOORDINATES |
| iva_PHONE_CONFERENCE_CALL |
| iva_PHONE_MAIN |
| iva_PHONE_MPC |
| iva_STEERING_SIDE_LEFT |
| iva_TC_TYPE_STEERING_LEFT |
| pia |
| speedlock |

### Nicht gesetzte Merkmale

Die übrigen 136 Einträge stehen auf `false`. Ein `false` ist der gemeldete Stand dieser F20, nicht der Beweis, dass die Funktion in jeder anderen Head Unit fehlt.


#### ADDRESS

| Schlüssel |
| --- |
| iva_ADDRESS_FORMAT_US |

#### ARMREST

| Schlüssel |
| --- |
| iva_ARMREST_ALL_CONTROL |

#### CAPTAINCHAIR

| Schlüssel |
| --- |
| iva_CAPTAINCHAIR |

#### CAR

| Schlüssel |
| --- |
| iva_CAR_SHARING |

#### CDMM

| Schlüssel |
| --- |
| iva_CDMM_TV_CAS_MENU |

#### CLIMATE

| Schlüssel |
| --- |
| iva_CLIMATE_SCENT_IONISATION |

#### COUNTRY

| Schlüssel |
| --- |
| iva_COUNTRY_CHINA |
| iva_COUNTRY_JAPAN |

#### DMB

| Schlüssel |
| --- |
| iva_DMB_FOR_TV |

#### ENT

| Schlüssel |
| --- |
| iva_ENT_AUX_HU |
| iva_ENT_AUX_RSE |
| iva_ENT_BLURAY_RSE |
| iva_ENT_BLURAY_SINGLE |
| iva_ENT_CDVD_CHANGER |
| iva_ENT_DVD |
| iva_ENT_DVD_SINGLE |
| iva_ENT_HDMI_RSE |
| iva_ENT_MC_AVAILABLE |
| iva_ENT_MTP_OFF |
| iva_ENT_RADIO_COUNTRY_US |
| iva_ENT_RADIO_DAB |
| iva_ENT_RADIO_DMB |
| iva_ENT_RADIO_DMB_VIDEO |
| iva_ENT_RADIO_FREQ_COLUMN |
| iva_ENT_RADIO_IBOC |
| iva_ENT_RADIO_SDARS |
| iva_ENT_TRAFFIC |
| iva_ENT_TV |
| iva_ENT_TV_AUDIOTRACK |
| iva_ENT_TV_BML |
| iva_ENT_TV_SUBTITLES |
| iva_ENT_TV_TELETEXT |
| iva_ENT_USB_AUDIO_SECOND |
| iva_ENT_USB_AUDIO_THIRD |
| iva_ENT_USB_VIDEO_FOR_IPOD_1 |
| iva_ENT_USB_VIDEO_FOR_IPOD_2 |
| iva_ENT_USB_VIDEO_FOR_USB_1 |
| iva_ENT_USB_VIDEO_FOR_USB_2 |
| iva_ENT_VIDEO |

#### HVAC

| Schlüssel |
| --- |
| iva_HVAC_SEATHEAT_DISTR_FOND |

#### MIRACAST

| Schlüssel |
| --- |
| iva_MIRACAST |

#### MYV

| Schlüssel |
| --- |
| iva_MYV_LIGHT_INTERIORLIGHT |
| iva_MYV_LIGHT_INTERIORLIGHT_BOWERSANDWILKINS |
| iva_MYV_LIGHT_INTERIORLIGHT_BRIGHTNESS |
| iva_MYV_LIGHT_INTERIORLIGHT_CHECKBOX |
| iva_MYV_LIGHT_INTERIORLIGHT_COLORS_11 |
| iva_MYV_LIGHT_INTERIORLIGHT_COLORS_6 |
| iva_MYV_LIGHT_INTERIORLIGHT_LICHTSCHWERT |
| iva_MYV_LIGHT_INTERIORLIGHT_PANORAMICROOF |
| iva_MYV_LIGHT_INTERIORLIGHT_REDUCEWHILEDRIVING |

#### NAVI

| Schlüssel |
| --- |
| iva_NAVI_EXISTS |

#### OFFICE

| Schlüssel |
| --- |
| iva_OFFICE |

#### PHONE

| Schlüssel |
| --- |
| iva_PHONE_OBJECT_PUSH_MENUE |
| iva_PHONE_RSE |

#### SEAT

| Schlüssel |
| --- |
| iva_SEAT_FRONT_MASSAGE |
| iva_SEAT_MULTIFUNCTION |
| iva_SEAT_REAR_MASSAGE |
| iva_SEAT_REAR_MULTIFUNCTION |
| iva_SEAT_TRAINING |

#### STEERING

| Schlüssel |
| --- |
| iva_STEERING_SIDE_RIGHT |

#### TC

| Schlüssel |
| --- |
| iva_TC_AMBIENT_LIGHT |
| iva_TC_AMBIENT_LIGHT_BRIGHTNESS |
| iva_TC_AMBIENT_LIGHT_COLOR_SWITCH_10_ENTRIES |
| iva_TC_AMBIENT_LIGHT_COLOR_SWITCH_7_ENTRIES |
| iva_TC_CAPTAINCHAIR |
| iva_TC_CDS_FKA_LUM_SUPPORT |
| iva_TC_CLIMATE_4_ZONES |
| iva_TC_CLIMATE_REAR |
| iva_TC_DIAGNOSE_TEST_MODE |
| iva_TC_EINZEL_SA |
| iva_TC_FOLDER_BROWSING |
| iva_TC_FRONT_SEAT_HEATING |
| iva_TC_FRONT_SEAT_LORDOSE |
| iva_TC_FRONT_SEAT_MASSAGE |
| iva_TC_FRONT_SEAT_MULTIFUNCTION |
| iva_TC_FRONT_SEAT_VENTILATION |
| iva_TC_HIGH_END_AUDIO_BW_FULL |
| iva_TC_HIGH_END_AUDIO_BW_NO_LIGHT |
| iva_TC_HIGH_END_AUDIO_BW_ONLY_LIGHT |
| iva_TC_IONISATION |
| iva_TC_LIGHT_SWORD |
| iva_TC_PANORAMIC_ROOF |
| iva_TC_PANORAMIC_ROOF_ILLUMINATED |
| iva_TC_PANORAMIC_ROOF_ILLUMINATED_COUPLED |
| iva_TC_PANORAMIC_ROOF_SPLIT |
| iva_TC_REAR_CURTAINS |
| iva_TC_REAR_SEAT_HEATING |
| iva_TC_REAR_SEAT_MASSAGE |
| iva_TC_REAR_SEAT_MULTIFUNCTION |
| iva_TC_REAR_SEAT_VENTILATION |
| iva_TC_REAR_WINDOW_CURTAIN |
| iva_TC_SEAT_AUTO_CLIMATE |
| iva_TC_SEAT_TRAINING |
| iva_TC_SLIDING_ROOF |
| iva_TC_TOUCH_COMMAND |
| iva_TC_TYPE_STEERING_RIGHT |
| iva_TC_V12_ENGINE_AVAILABLE |
| iva_TC_WLAN_HOTSPOT |

#### TV

| Schlüssel |
| --- |
| iva_TV_CHANNEL_DIVERSITY |

#### ohne Präfix

| Schlüssel |
| --- |
| a4axl |
| ambient_light |
| ambient_light_brightness |
| ambient_light_color_switch |
| captainchair |
| climate_4_zones |
| climate_rear_extended |
| eco_conf_climate |
| eco_conf_light_sight |
| eco_conf_seatheating |
| einzel_sa |
| high_end_audio_bw |
| ionisation |
| light_sword |
| map |
| navi |
| panoramic_roof_illuminated |
| rear_and_side_window_curtain |
| rear_window_curtain |
| seat_auto_climate |
| seat_front_lordose |
| seat_front_massage |
| seat_heating_front |
| seat_heating_rear |
| seat_multifunction |
| seat_rear_massage |
| seat_rear_multifunction |
| seat_training |
| seat_ventilation_front |
| seat_ventilation_rear |
| sliding_roof |
| speech2text |
| svs |
| touch_command |
| tts |
| voice |
| wlan_hotspot |

## CDS, die Fahrzeugwerte

### Eigener Client

CDS beginnt nicht auf dem RHMI-Handle der Capabilities. Das Telefon öffnet eine weitere BCL-Quelle, wiederholt dort SAS und ruft `cds_create` auf. Die Antwort ist eine Ganzzahl, der CDS-Handle. Alle folgenden Aufrufe tragen dieses Handle.

| Richtung | Methode | Hash |
|---|---|---|
| Telefon → Head Unit | `cds_create` | `0x3376152B` |
| Head Unit → Telefon | `_result_cds_create` | `0x0C779EEE` |
| Telefon → Head Unit | `cds_getVersion` | `0x724CF591` |
| Head Unit → Telefon | `_result_cds_getVersion` | `0xE631DC54` |
| Telefon → Head Unit | `cds_getPropertyAsync` | `0xBAA6A200` |
| Head Unit → Telefon | `_result_cds_getPropertyAsync` | `0xCD863443` |
| Telefon → Head Unit | `cds_addPropertyChangedEventHandler` | `0x9F806EBD` |
| Head Unit → Telefon | `_result_cds_addPropertyChangedEventHandler` | `0xFA832680` |
| Head Unit → Telefon | `cds_onPropertyChangedEvent` | `0xAE0D3D69` |

`cds_getVersion` erwartet dasselbe `VersionInfo` 4.0.0 wie `ver_getVersion`: Felder `major`, `minor`, `revision` mit 4, 0, 0. Eine nackte Ganzzahl verwirft AAIdrive, und die Sitzung fällt.

Get und Abo quittiert die Head Unit zuerst mit einer leeren Void-Antwort auf den jeweiligen `_result_`. Den Wert schickt sie danach als eigenes Ereignis `cds_onPropertyChangedEvent`. Die Felder sind:

| Feld | Inhalt |
|---|---|
| `messageId` | Neue Nachrichtennummer der Head Unit |
| `handle` | Der Handle aus `cds_create` |
| `ident` | Die numerische Kennung als Text, zum Beispiel `83` für `vehicle.language` |
| `propertyName` | Der Punktname, zum Beispiel `vehicle.language` |
| `propertyValue` | Ein JSON-Text, zum Beispiel `{"language":1}` |

AAIdrive ordnet das Ereignis über `ident` zu und ignoriert den Namen. Die Kennung `0` wirft es weg. Eine Antwort mit `ident` 0 lässt `vehicle.language` deshalb nie ankommen, und Musik sowie der App-Manager starten nicht. iDriveSim setzt die Kennung aus dem CDS-Profil oder aus `fixtures/bmw/f20-hs/cds_property_idents.json` (265 Namen). Fehlt der Name dort, bleibt die Kennung `0`. Feste JSON-Werte und das F20-Idle-Profil stehen in [FIELD-CDS](../FIELD-CDS.md).

Ein unbekannter Name bekommt im Simulator trotzdem eine Void-Quittung und ein Ereignis. Der JSON-Wert ist dann `{ "<letztes Namensstück>": 0 }`. Das ist ein Platzhalter, kein gemessener Fahrzeugwert. Eine Anfrage ohne lesbaren `propertyName` endet bei `cds_void_no_property` und ohne Ereignis.

Die Hilfsapp liest diese Ereignisse und schreibt sie nicht zurück. Es gibt in diesem Stand keinen CDS-Schreibaufruf, den wir belegen.

### Werte, die diese Sitzungen schon anfassen

Die linke Spalte ist die Kennung aus `CDSProperty`. Die Sätze zum 10. Dezember stammen aus dem Journal von iDriveSim und aus [dem Mitschnitt desselben Tages](../lab-results-2026-12-10-capture.md). Der Mitschnitt belegt die Abos. Er belegt nicht den JSON-Inhalt, den die echte F20 dafür zurückgegeben hat. Die genannten Simulatorwerte sind die festen Antworten von `EtchSasStub`.

| ident | Eigenschaft | Beleg |
| --- | --- | --- |
| 83 | vehicle.language | Sprache, Wert 1 ist Deutsch. Ohne diese Eigenschaft startet AAIdrive Musik und App-Manager nicht. |
| 82 | vehicle.country | Land. Im Simulator steht country 4. |
| 87 | vehicle.VIN | Fahrgestellnummer. Im Simulator WBATESTSIM0000001, Anzeige VSIM0001. |
| 84 | vehicle.type | Fahrzeugtyp-Code. Im Simulator type 15. Die Capabilities nennen zusätzlich den Text F20. |
| 85 | vehicle.unitSpeed | Geschwindigkeitseinheit. |
| 86 | vehicle.units | Übrige Einheiten. |
| 95 | hmi.iDrive | iDrive-Generation. Im Simulator iDrive 5. |
| 114 | hmi.graphicalContext | Grafischer HMI-Kontext. Im Mitschnitt vom 10. Dezember abonniert. |
| 62 | navigation.GPSPosition | Position. Der Simulator antwortet mit einem Platzhalter 0, nicht mit einem GPS-Objekt. |
| 61 | navigation.GPSExtendedInfo | Erweiterte Position. Im Mitschnitt abonniert. |
| 63 | navigation.guidanceStatus | Zielführungsstatus. Im Mitschnitt abonniert. |
| 57 | navigation.currentPositionDetailedInfo | Detaillierte Position. Im Mitschnitt abonniert. |
| 66 | navigation.nextDestination | Nächstes Ziel. AAIdrive fragt es an. |
| 47 | engine.info | Motorinfo. Im Mitschnitt abonniert. |
| 50 | engine.RPMSpeed | Drehzahl. Name aus dem CDS-Katalog. |
| 42 | driving.speedActual | Ist-Geschwindigkeit. Ident 42, am 10. Dezember im Journal. |
| 43 | driving.speedDisplayed | Angezeigte Geschwindigkeit. |
| 45 | driving.mode | Fahrmodus. Im Journal vom 10. Dezember. |
| 39 | driving.odometer | Kilometerstand. |
| 96 | driving.ecoRangeWon | Gewonnene Reichweite. Ident 96, am 10. Dezember im Journal. |
| 110 | driving.drivingStyle | Fahrstil. Im Journal vom 10. Dezember. |
| 93 | sensors.SOCBatteryHybrid | Hybrid-Ladezustand. Im Mitschnitt als Abo genannt. |
| 71 | sensors.fuel | Kraftstoff. Im Journal vom 10. Dezember. |
| 78 | sensors.temperatureExterior | Außentemperatur. Im Journal vom 10. Dezember. |
| 70 | sensors.doors | Türen. |
| 730 | sensors.tirePressureWarning | Reifendruckwarnung. Der Zahlenwert 2,5 bar in der Vorschau ist ein Foto, kein CDS-Wert. |
| 21 | controls.sunroof | Schiebedach. Ident 21, am 10. Dezember im Journal. |
| 23 | controls.windowDriverFront | Fenster vorn links. |
| 11 | communication.lastCallInfo | Letzter Anruf. Im Journal vom 10. Dezember. |

Feste Antworten des Simulators, zusätzlich zu den Platzhaltern:

| Eigenschaft | JSON |
|---|---|
| `vehicle.VIN` | `{"VIN":"WBATESTSIM0000001"}` |
| `vehicle.language` | `{"language":1}` |
| `vehicle.country` | `{"country":4}` |
| `vehicle.type` | `{"type":15}` |
| `hmi.iDrive` | `{"iDrive":5}` |

### Katalog der 266 Namen

`CDSProperty` führt 266 Paare aus Kennung und Name. Die Kennungen sind nicht lückenlos. Zwischen 111 und 500 und an mehreren späteren Stellen fehlen Nummern. Eine fehlende Nummer ist kein Wert, den die F20 schuldet. Ein Name in dieser Liste ist auch noch kein Beweis, dass diese F20 ihn implementiert. Er ist der Name, unter dem das Telefon anfragen kann.

Die Gruppen sind das erste Stück des Punktnamens.


#### vehicle (17)

| ident | Eigenschaft |
| --- | --- |
| 82 | vehicle.country |
| 83 | vehicle.language |
| 84 | vehicle.type |
| 85 | vehicle.unitSpeed |
| 86 | vehicle.units |
| 87 | vehicle.VIN |
| 108 | vehicle.systemTime |
| 109 | vehicle.time |
| 740 | vehicle.dayNightChangeOver |
| 741 | vehicle.interactionDetection |
| 742 | vehicle.powerStateHeadUnit |
| 743 | vehicle.partialNetworkRequest |
| 744 | vehicle.statePWF |
| 745 | vehicle.userTimeZone |
| 746 | vehicle.fasStatus |
| 747 | vehicle.partType |
| 748 | vehicle.fastCharging |

#### hmi (9)

| ident | Eigenschaft |
| --- | --- |
| 95 | hmi.iDrive |
| 113 | hmi.tts |
| 114 | hmi.graphicalContext |
| 680 | hmi.videolock |
| 681 | hmi.spellerInput |
| 682 | hmi.displayControl |
| 683 | hmi.httpTransfer |
| 684 | hmi.statistic |
| 685 | hmi.seeAllInfo |

#### sensors (21)

| ident | Eigenschaft |
| --- | --- |
| 68 | sensors.battery |
| 70 | sensors.doors |
| 71 | sensors.fuel |
| 72 | sensors.PDCRangeFront |
| 73 | sensors.PDCRangeRear |
| 74 | sensors.PDCStatus |
| 76 | sensors.seatOccupiedPassenger |
| 77 | sensors.seatbelt |
| 78 | sensors.temperatureExterior |
| 79 | sensors.temperatureInterior |
| 81 | sensors.trunk |
| 93 | sensors.SOCBatteryHybrid |
| 94 | sensors.batteryTemp |
| 104 | sensors.lid |
| 105 | sensors.seatOccupiedDriver |
| 106 | sensors.seatOccupiedRearLeft |
| 107 | sensors.seatOccupiedRearRight |
| 115 | sensors.PDCRangeFront2 |
| 116 | sensors.PDCRangeRear2 |
| 730 | sensors.tirePressureWarning |
| 731 | sensors.childSafetyLock |

#### driving (42)

| ident | Eigenschaft |
| --- | --- |
| 28 | driving.acceleration |
| 29 | driving.acceleratorPedal |
| 30 | driving.averageConsumption |
| 31 | driving.averageSpeed |
| 32 | driving.brakeContact |
| 34 | driving.clutchPedal |
| 35 | driving.DSCActive |
| 36 | driving.ecoTip |
| 37 | driving.gear |
| 38 | driving.keyPosition |
| 39 | driving.odometer |
| 40 | driving.parkingBrake |
| 41 | driving.shiftIndicator |
| 42 | driving.speedActual |
| 43 | driving.speedDisplayed |
| 44 | driving.steeringWheel |
| 45 | driving.mode |
| 90 | driving.SOCHoldState |
| 91 | driving.electricalPowerDistribution |
| 92 | driving.displayRangeElectricVehicle |
| 96 | driving.ecoRangeWon |
| 99 | driving.ecoRange |
| 100 | driving.FDRControl |
| 101 | driving.keyNumber |
| 110 | driving.drivingStyle |
| 590 | driving.mode35up |
| 591 | driving.trafficSignInfo1 |
| 592 | driving.trafficSignInfo2 |
| 593 | driving.trafficSignInfo3 |
| 594 | driving.trafficSignInfo4 |
| 595 | driving.trafficSignInfoVisibility |
| 596 | driving.rsConfigStatus |
| 597 | driving.orNPITextMessage |
| 598 | driving.orInfo |
| 599 | driving.sliTextMessage |
| 600 | driving.sliNextSpeedLimitRecognition |
| 601 | driving.sliActualSpeedLimitInfo |
| 602 | driving.laneBoundariesLoFrq |
| 603 | driving.laneBoundaries |
| 604 | driving.laneChange |
| 605 | driving.signRecognitionFrontCamera |
| 606 | driving.envLearning |

#### engine (8)

| ident | Eigenschaft |
| --- | --- |
| 46 | engine.consumption |
| 47 | engine.info |
| 50 | engine.RPMSpeed |
| 51 | engine.status |
| 52 | engine.temperature |
| 53 | engine.torque |
| 88 | engine.rangeCalc |
| 89 | engine.electricVehicleMode |

#### controls (18)

| ident | Eigenschaft |
| --- | --- |
| 12 | controls.convertibleTop |
| 13 | controls.cruiseControl |
| 15 | controls.defrostRear |
| 16 | controls.headlights |
| 18 | controls.lights |
| 20 | controls.startStopStatus |
| 21 | controls.sunroof |
| 22 | controls.turnSignal |
| 23 | controls.windowDriverFront |
| 24 | controls.windowDriverRear |
| 25 | controls.windowPassengerFront |
| 26 | controls.windowPassengerRear |
| 27 | controls.windshieldWiper |
| 98 | controls.startStopLEDs |
| 580 | controls.sunroof2 |
| 581 | controls.tcProxy |
| 582 | controls.shadowingRoof |
| 583 | controls.sunblind |

#### climate (22)

| ident | Eigenschaft |
| --- | --- |
| 1 | climate.ACCompressor |
| 3 | climate.ACMode |
| 4 | climate.ACSystemTemperatures |
| 5 | climate.driverSettings |
| 6 | climate.passengerSettings |
| 7 | climate.residualHeat |
| 8 | climate.seatHeatDriver |
| 9 | climate.seatHeatPassenger |
| 97 | climate.airConditionerCompressor |
| 500 | climate.seatHeatDRR |
| 501 | climate.seatHeatPSR |
| 502 | climate.seatClimate |
| 503 | climate.seatClimatePassenger |
| 504 | climate.seatClimateDRR |
| 505 | climate.seatClimatePSR |
| 506 | climate.fondSettings |
| 507 | climate.ventilation |
| 508 | climate.seatAutoClimateDR |
| 509 | climate.seatAutoClimatePS |
| 510 | climate.seatAutoClimateDRR |
| 511 | climate.seatAutoClimatePSR |
| 512 | climate.armRestHeating |

#### comfort (13)

| ident | Eigenschaft |
| --- | --- |
| 521 | comfort.seatControlPS |
| 522 | comfort.seatControlDRR |
| 523 | comfort.seatControlPSR |
| 524 | comfort.seatMassageRL |
| 525 | comfort.seatControlRR |
| 526 | comfort.seatLumbarRL |
| 527 | comfort.seatLumbarRR |
| 528 | comfort.scentGenerator |
| 529 | comfort.ambientLight |
| 530 | comfort.ambientColour |
| 531 | comfort.bodyTraining |
| 532 | comfort.bodyTrainingStatus |
| 533 | comfort.seatMemory |

#### communication (21)

| ident | Eigenschaft |
| --- | --- |
| 10 | communication.currentCallInfo |
| 11 | communication.lastCallInfo |
| 540 | communication.contactList |
| 541 | communication.contactDetail |
| 542 | communication.contactPicture |
| 543 | communication.contactServiceProvider |
| 544 | communication.controlCall |
| 545 | communication.call |
| 546 | communication.phoneStatus |
| 547 | communication.callStatus0 |
| 548 | communication.callStatus1 |
| 549 | communication.controlPhone |
| 550 | communication.phone |
| 551 | communication.callDuration0 |
| 552 | communication.callDuration1 |
| 553 | communication.callInfo0 |
| 554 | communication.callInfo1 |
| 555 | communication.callAvailability |
| 556 | communication.gsmSIAStatus |
| 557 | communication.infoPlus |
| 558 | communication.atmId |

#### navigation (30)

| ident | Eigenschaft |
| --- | --- |
| 57 | navigation.currentPositionDetailedInfo |
| 59 | navigation.finalDestination |
| 60 | navigation.finalDestinationDetailedInfo |
| 61 | navigation.GPSExtendedInfo |
| 62 | navigation.GPSPosition |
| 63 | navigation.guidanceStatus |
| 65 | navigation.infoToNextDestination |
| 66 | navigation.nextDestination |
| 67 | navigation.nextDestinationDetailedInfo |
| 102 | navigation.infoToFinalDestination |
| 103 | navigation.units |
| 112 | navigation.routeElapsedInfo |
| 701 | navigation.mapFeature |
| 702 | navigation.triplist |
| 703 | navigation.showDestination |
| 704 | navigation.currentPositionCountry |
| 705 | navigation.getCABUrl |
| 706 | navigation.onlineStartUseCase.POIEnrichment |
| 707 | navigation.onlineStartUseCase.PictureOnDestination |
| 708 | navigation.onlineStartUseCase.OnlineSearch |
| 709 | navigation.onlineStartUseCase.IntermodalInformation |
| 710 | navigation.onlineStartUseCase.IntermodalRouteChange |
| 711 | navigation.onlineStartUseCase.IntermodalRouteInfo |
| 712 | navigation.onlineStartUseCase.CountryInformation |
| 713 | navigation.onlineStartUseCase.RouteInfoUploadBrowser |
| 714 | navigation.onlineStartUseCase.TripChoiceHMI |
| 715 | navigation.requestJourneys |
| 716 | navigation.onlineAppInformation |
| 717 | navigation.poiCategorySearch |
| 718 | navigation.naviguidanceinfo |

#### entertainment (56)

| ident | Eigenschaft |
| --- | --- |
| 54 | entertainment.multimedia |
| 55 | entertainment.radioFrequency |
| 56 | entertainment.radioStation |
| 620 | entertainment.descriptionCurrentSource |
| 621 | entertainment.statusAvailableSources |
| 622 | entertainment.statusAllowedSources |
| 623 | entertainment.mediabrowsing |
| 624 | entertainment.tuner.statusCurrentSource |
| 625 | entertainment.tuner.statusPlayback |
| 626 | entertainment.tuner.statusMetaInfo |
| 627 | entertainment.tuner.info |
| 628 | entertainment.tuner.playList |
| 629 | entertainment.tuner.coverArt |
| 630 | entertainment.tuner.epgEvent |
| 631 | entertainment.tuner.signalQuality |
| 632 | entertainment.rhmi.statusCurrentSource |
| 633 | entertainment.rhmi.coverArt |
| 634 | entertainment.rhmi.providerLogo |
| 635 | entertainment.rhmi.statusMetaInfo |
| 636 | entertainment.md.coverArt |
| 637 | entertainment.md.statusCurrentSource |
| 638 | entertainment.md.mediabrowsing |
| 639 | entertainment.md.statusPlayback |
| 640 | entertainment.md.controlPlayback |
| 641 | entertainment.md.statusMetaInfo |
| 642 | entertainment.md.playList |
| 643 | entertainment.md.random |
| 644 | entertainment.md.browsingCapabilities |
| 645 | entertainment.md.playingCapabilities |
| 646 | entertainment.drive.coverArt |
| 647 | entertainment.drive.statusCurrentSource |
| 648 | entertainment.drive.playList |
| 649 | entertainment.drive.statusPlayback |
| 650 | entertainment.drive.controlPlayback |
| 651 | entertainment.drive.statusMetaInfo |
| 652 | entertainment.drive.chapterList |
| 653 | entertainment.drive.subtitle |
| 654 | entertainment.drive.language |
| 655 | entertainment.drive.videoAngle |
| 656 | entertainment.drive.controlCurrentSource |
| 657 | entertainment.drive.random |
| 658 | entertainment.drive.colorButtonColorList |
| 659 | entertainment.drive.pipSuppress |
| 660 | entertainment.drive.blurayMemory |
| 661 | entertainment.drive.mediabrowsing |
| 662 | entertainment.video.statusCurrentSource |
| 663 | entertainment.video.statusPlayback |
| 664 | entertainment.video.playList |
| 665 | entertainment.video.statusMetaInfo |
| 666 | entertainment.video.subtitle |
| 667 | entertainment.video.language |
| 668 | entertainment.video.controlCurrentSource |
| 669 | entertainment.video.epgEvent |
| 670 | entertainment.video.signalQuality |
| 671 | entertainment.video.teletext |
| 672 | entertainment.video.stationScan |

#### api (2)

| ident | Eigenschaft |
| --- | --- |
| 118 | api.carcloud |
| 119 | api.startJSApp |

#### cds (1)

| ident | Eigenschaft |
| --- | --- |
| 117 | cds.apiRegistry |

#### rhmi (1)

| ident | Eigenschaft |
| --- | --- |
| 687 | rhmi.lumValues |

#### mmi (1)

| ident | Eigenschaft |
| --- | --- |
| 686 | mmi.rseAccess |

#### atm (1)

| ident | Eigenschaft |
| --- | --- |
| 688 | atm.atmSettings |

#### specialvehicle (1)

| ident | Eigenschaft |
| --- | --- |
| 725 | specialvehicle.menucontrol |

#### replaying (1)

| ident | Eigenschaft |
| --- | --- |
| 0 | replaying |

#### navigation_GPSRawData (1)

| ident | Eigenschaft |
| --- | --- |
| 700 | navigation_GPSRawData |

## Was davon die Hilfsapp aufzeichnet

Die Hilfsapp aus [dem Konzept](android-hilfsapp.md) fordert die Feldmap mit `rhmi_getCapabilities` an und speichert alle 176 Paare. Auf einem eigenen CDS-Client abonniert sie danach nur Eigenschaften, deren Kennung in der Tabelle oben steht, und schreibt zu jedem Ereignis Handle, `ident`, Name, JSON und die Bytezahl. Eine Kennung `0` bleibt als Fehler im Protokoll stehen. Sie schreibt keine Fahrzeugwerte zurück und leitet aus einem `false` in den Capabilities keine Bedienung ab.

**Umsetzung im Labor:** [iDriveLab](https://github.com/MPunktBPunkt/iDriveLab) schreibt die dekodierte Map nach `capabilities.json` und legt Sessions unter `~/idrive-lab/inbox/session-<id>/` ab. Ablage, Format und Agent-Hinweise für iDriveSim: [IDRIVELAB-SESSION-INBOX.md](../IDRIVELAB-SESSION-INBOX.md).
