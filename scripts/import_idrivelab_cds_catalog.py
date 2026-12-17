#!/usr/bin/env python3
"""Build the F20 tunnel snapshot from iDriveLab's public catalog and two reference sessions.

Run with Python 3.10+: python -B scripts/import_idrivelab_cds_catalog.py [--examples DIR]
The session payloads are for comparison only. Never export a redacted example from a log.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from collections import Counter, defaultdict
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
EXAMPLES = REPO.parents[1] / "iDriveLab-main/iDriveLab-main/docs/examples"
OUTPUT = REPO / "fixtures/bmw/f20-tunnel-20261216/cds_field.json"
SESSIONS = {
    "session-20261216-075256": "F20 myBMW tunnel / iDriveLab 0.4.4 / core probe",
    "session-20261216-080626": "F20 myBMW tunnel / iDriveLab 0.4.5 / full Kit probe",
}
CLASSES = {"VALUE", "SENTINEL", "ERROR", "EMPTY", "OPEN"}

# Only these catalog payloads may contribute measurements. Validate the complete
# shape, not just the top-level name: a numeric contact ID is not safe telemetry.
SCALARS = set("""
climate.ACCompressor climate.residualHeat climate.seatHeatDriver climate.seatHeatPassenger
controls.defrostRear controls.headlights controls.startStopLEDs controls.startStopStatus
controls.turnSignal controls.windshieldWiper driving.FDRControl driving.brakeContact
driving.ecoRange driving.ecoRangeWon driving.gear driving.keyNumber driving.mode
driving.orInfo driving.orNPITextMessage driving.parkingBrake driving.shiftIndicator
driving.sliTextMessage driving.speedActual driving.trafficSignInfoVisibility
engine.RPMSpeed engine.consumption engine.status engine.torque sensors.PDCStatus
sensors.SOCBatteryHybrid sensors.battery sensors.lid sensors.seatOccupiedDriver
sensors.seatOccupiedPassenger sensors.seatOccupiedRearLeft sensors.seatOccupiedRearRight
sensors.temperatureExterior sensors.temperatureInterior sensors.trunk vehicle.country
vehicle.dayNightChangeOver vehicle.language
""".split())
PDC_FIELDS = "outLeft left middleLeft middleRight right outRight"
SETTINGS_FIELDS = "desiredTemperature program automaticBlower"
STRUCTURES = {
    "climate.ACMode": "maxCool recirculation defrost",
    "climate.ACSystemTemperatures": "evaporator heatExchanger",
    "climate.airConditionerCompressor": "actualPower dualMode actualTorque",
    "climate.driverSettings": SETTINGS_FIELDS,
    "climate.passengerSettings": SETTINGS_FIELDS,
    "controls.cruiseControl": "desiredSpeed status",
    "controls.lights": "brights parking frontFog rearFog",
    "driving.acceleration": "lateral longitudinal",
    "driving.averageConsumption": "averageConsumption1 averageConsumption2 unit",
    "driving.averageSpeed": "averageSpeed1 averageSpeed2 unit",
    "driving.drivingStyle": "accelerate brake shift",
    "driving.laneBoundaries": "",
    "driving.laneBoundariesLoFrq": "",
    "driving.laneChange": "",
    "driving.rsConfigStatus": "CountryCodingSpeedSigns UnitSpeedLimit",
    "driving.sliActualSpeedLimitInfo": "actualClearingSpeedLimit actualSpeedLimit",
    "driving.sliNextSpeedLimitRecognition": "nextClearingSpeedLimit nextSpeedLimit",
    "driving.steeringWheel": "angle speed error",
    "engine.info": "numberOfGears numberOfCylinders fuelType gearboxType displacement",
    "engine.temperature": "engine oil",
    "sensors.PDCRangeFront": PDC_FIELDS,
    "sensors.PDCRangeRear": PDC_FIELDS,
    "sensors.doors": "driver passenger driverRear passengerRear",
    "sensors.fuel": "range reserve tanklevel",
    "sensors.seatbelt": "driverFront passengerFront driverRear passengerRear centerRear",
    "sensors.tirePressureWarning": "status",
}

# Signal descriptions, not inferred units, enumerations or equipment guarantees.
MEANINGS = {
    "api.carcloud": "Car cloud API",
    "api.startJSApp": "JavaScript application start",
    "atm.atmSettings": "ATM settings",
    "cds.apiRegistry": "CDS API registry",
    "climate.ACCompressor": "Air conditioning compressor state",
    "climate.ACMode": "Cooling, recirculation and defrost settings",
    "climate.ACSystemTemperatures": "Evaporator and heat exchanger temperatures",
    "climate.airConditionerCompressor": "Compressor power, mode and torque",
    "climate.armRestHeating": "Armrest heating",
    "climate.driverSettings": "Driver temperature, program and blower settings",
    "climate.fondSettings": "Rear climate settings",
    "climate.passengerSettings": "Passenger temperature, program and blower settings",
    "climate.residualHeat": "Residual heat setting",
    "climate.seatAutoClimateDR": "Automatic seat climate, driver",
    "climate.seatAutoClimateDRR": "Automatic seat climate, driver side rear",
    "climate.seatAutoClimatePS": "Automatic seat climate, passenger",
    "climate.seatAutoClimatePSR": "Automatic seat climate, passenger side rear",
    "climate.seatClimate": "Seat climate",
    "climate.seatClimateDRR": "Seat climate, driver side rear",
    "climate.seatClimatePSR": "Seat climate, passenger side rear",
    "climate.seatClimatePassenger": "Passenger seat climate",
    "climate.seatHeatDRR": "Seat heating, driver side rear",
    "climate.seatHeatDriver": "Driver seat heating level",
    "climate.seatHeatPSR": "Seat heating, passenger side rear",
    "climate.seatHeatPassenger": "Passenger seat heating level",
    "climate.ventilation": "Ventilation settings",
    "comfort.ambientColour": "Ambient lighting colour",
    "comfort.ambientLight": "Ambient lighting",
    "comfort.bodyTraining": "Body training function",
    "comfort.bodyTrainingStatus": "Body training status",
    "comfort.scentGenerator": "Cabin fragrance system",
    "comfort.seatControlDRR": "Seat adjustment, driver side rear",
    "comfort.seatControlPS": "Passenger seat adjustment",
    "comfort.seatControlPSR": "Seat adjustment, passenger side rear",
    "comfort.seatControlRR": "Right rear seat adjustment",
    "comfort.seatLumbarRL": "Left rear lumbar support",
    "comfort.seatLumbarRR": "Right rear lumbar support",
    "comfort.seatMassageRL": "Left rear seat massage",
    "comfort.seatMemory": "Seat memory",
    "communication.atmId": "ATM identifier",
    "communication.call": "Telephone call",
    "communication.callAvailability": "Calling availability",
    "communication.contactDetail": "Contact details",
    "communication.contactList": "Contact list",
    "communication.contactPicture": "Contact image",
    "communication.contactServiceProvider": "Contact service provider",
    "communication.controlCall": "Call control",
    "communication.controlPhone": "Phone control",
    "communication.currentCallInfo": "Current call information",
    "communication.gsmSIAStatus": "GSM SIA state",
    "communication.lastCallInfo": "Previous call information",
    "communication.phone": "Phone information",
    "communication.phoneStatus": "Phone state",
    "controls.convertibleTop": "Convertible roof state",
    "controls.cruiseControl": "Cruise control set speed and state",
    "controls.defrostRear": "Rear window defroster state",
    "controls.headlights": "Headlight state",
    "controls.lights": "High beam, parking and fog light states",
    "controls.shadowingRoof": "Roof shading",
    "controls.startStopLEDs": "Start/stop indicators",
    "controls.startStopStatus": "Start/stop state",
    "controls.sunblind": "Sun blind",
    "controls.sunroof": "Sunroof opening, tilt and status",
    "controls.sunroof2": "Second sunroof",
    "controls.turnSignal": "Turn indicator state",
    "controls.windowDriverFront": "Front driver-side window position and status",
    "controls.windowPassengerFront": "Front passenger-side window position and status",
    "controls.windowDriverRear": "Rear driver-side window position and status",
    "controls.windowPassengerRear": "Rear passenger-side window position and status",
    "controls.windshieldWiper": "Windshield wiper state",
    "driving.DSCActive": "Dynamic stability control activity",
    "driving.FDRControl": "FDR control code",
    "driving.SOCHoldState": "Charge hold state",
    "driving.acceleration": "Lateral and longitudinal acceleration",
    "driving.acceleratorPedal": "Accelerator pedal position",
    "driving.averageConsumption": "Two average consumption readings and unit code",
    "driving.averageSpeed": "Two average speed readings and unit code",
    "driving.brakeContact": "Brake contact state",
    "driving.clutchPedal": "Clutch pedal position",
    "driving.displayRangeElectricVehicle": "Displayed electric range",
    "driving.drivingStyle": "Acceleration, braking and shifting indicators",
    "driving.ecoRange": "Eco range estimate",
    "driving.ecoRangeWon": "Eco range gained",
    "driving.ecoTip": "Economy driving advice",
    "driving.electricalPowerDistribution": "Electrical power distribution",
    "driving.gear": "Gear code",
    "driving.keyNumber": "Key index",
    "driving.keyPosition": "Ignition key position",
    "driving.laneBoundaries": "Lane boundaries",
    "driving.laneBoundariesLoFrq": "Low-frequency front lane boundaries",
    "driving.laneChange": "Lane change information",
    "driving.mode": "Driving mode code",
    "driving.mode35up": "35up driving mode",
    "driving.odometer": "Total distance travelled",
    "driving.orInfo": "OR information code",
    "driving.orNPITextMessage": "OR NPI message code",
    "driving.parkingBrake": "Parking brake state",
    "driving.rsConfigStatus": "Speed sign coding and speed limit unit",
    "driving.shiftIndicator": "Gear shift indicator",
    "driving.signRecognitionFrontCamera": "Front camera traffic sign recognition",
    "driving.sliActualSpeedLimitInfo": "Current speed limit and cancellation code",
    "driving.sliNextSpeedLimitRecognition": "Next speed limit and cancellation code",
    "driving.sliTextMessage": "Speed limit information message code",
    "driving.speedActual": "Actual vehicle speed",
    "driving.speedDisplayed": "Displayed vehicle speed",
    "driving.steeringWheel": "Steering angle, speed and error field",
    "driving.trafficSignInfoVisibility": "Traffic sign information visibility",
    "engine.RPMSpeed": "Engine speed in revolutions per minute",
    "engine.consumption": "Engine consumption reading",
    "engine.electricVehicleMode": "Electric vehicle mode",
    "engine.info": "Engine and transmission specifications",
    "engine.rangeCalc": "Calculated remaining range",
    "engine.status": "Engine state",
    "engine.temperature": "Engine and oil temperatures",
    "engine.torque": "Engine torque",
    "entertainment.descriptionCurrentSource": "Current media source description",
    "entertainment.multimedia": "Multimedia information",
    "entertainment.radioFrequency": "Radio tuning frequency",
    "entertainment.radioStation": "Radio station",
    "entertainment.statusAllowedSources": "Permitted media sources",
    "entertainment.statusAvailableSources": "Available media sources",
    "hmi.displayControl": "Display control",
    "hmi.graphicalContext": "Current graphical user interface context",
    "hmi.httpTransfer": "HTTP transfer information",
    "hmi.iDrive": "iDrive controller information",
    "hmi.spellerInput": "Text entry via speller",
    "hmi.statistic": "HMI statistics",
    "hmi.tts": "Speech synthesis",
    "hmi.videolock": "Video lock state",
    "mmi.rseAccess": "Rear seat entertainment access",
    "navigation.GPSExtendedInfo": "Extended positioning information",
    "navigation.GPSPosition": "Satellite positioning fix",
    "navigation.currentPositionCountry": "Current country",
    "navigation.currentPositionDetailedInfo": "Current position details",
    "navigation.finalDestination": "Final destination",
    "navigation.finalDestinationDetailedInfo": "Final destination details",
    "navigation.getCABUrl": "CAB URL request",
    "navigation.guidanceStatus": "Route guidance state",
    "navigation.infoToFinalDestination": "Route information to final destination",
    "navigation.infoToNextDestination": "Route information to next destination",
    "navigation.mapFeature": "Map feature information",
    "navigation.naviguidanceinfo": "Route guidance information",
    "navigation.nextDestination": "Next destination",
    "navigation.nextDestinationDetailedInfo": "Next destination details",
    "navigation.onlineAppInformation": "Online application information",
    "navigation.onlineStartUseCase.CountryInformation": "Online country information",
    "navigation.onlineStartUseCase.IntermodalInformation": "Intermodal travel information",
    "navigation.onlineStartUseCase.IntermodalRouteChange": "Intermodal route change",
    "navigation.onlineStartUseCase.IntermodalRouteInfo": "Intermodal route information",
    "navigation.onlineStartUseCase.OnlineSearch": "Online search",
    "navigation.onlineStartUseCase.POIEnrichment": "Additional point of interest data",
    "navigation.onlineStartUseCase.PictureOnDestination": "Destination image",
    "navigation.onlineStartUseCase.RouteInfoUploadBrowser": "Route information upload browser",
    "navigation.onlineStartUseCase.TripChoiceHMI": "Trip selection interface",
    "navigation.poiCategorySearch": "Point of interest category search",
    "navigation.requestJourneys": "Journey request",
    "navigation.routeElapsedInfo": "Elapsed route information",
    "navigation.showDestination": "Destination display",
    "navigation.triplist": "Trip list",
    "navigation.units": "Navigation unit settings",
    "navigation_GPSRawData": "Raw positioning information",
    "sensors.PDCRangeFront": "Front parking sensor readings",
    "sensors.PDCRangeFront2": "Additional front parking sensor readings",
    "sensors.PDCRangeRear": "Rear parking sensor readings",
    "sensors.PDCRangeRear2": "Additional rear parking sensor readings",
    "sensors.PDCStatus": "Parking distance control state",
    "sensors.SOCBatteryHybrid": "Hybrid battery state of charge",
    "sensors.battery": "Battery reading",
    "sensors.batteryTemp": "Battery temperature",
    "sensors.childSafetyLock": "Child safety lock state",
    "sensors.doors": "Door states by side and row",
    "sensors.fuel": "Remaining range, reserve and tank level",
    "sensors.lid": "Lid state",
    "sensors.seatOccupiedDriver": "Driver seat occupancy code",
    "sensors.seatOccupiedPassenger": "Passenger seat occupancy code",
    "sensors.seatOccupiedRearLeft": "Left rear seat occupancy code",
    "sensors.seatOccupiedRearRight": "Right rear seat occupancy code",
    "sensors.seatbelt": "Seat belt states by seat",
    "sensors.temperatureExterior": "Outside temperature",
    "sensors.temperatureInterior": "Cabin temperature",
    "sensors.tirePressureWarning": "Tyre pressure warning state",
    "sensors.trunk": "Trunk state",
    "specialvehicle.menucontrol": "Special vehicle menu control",
    "vehicle.country": "Vehicle country setting code",
    "vehicle.dayNightChangeOver": "Day/night switching state",
    "vehicle.fastCharging": "Fast charging state",
    "vehicle.interactionDetection": "User interaction detection",
    "vehicle.language": "Vehicle language setting code",
    "vehicle.partType": "Part type code",
    "vehicle.partialNetworkRequest": "Partial network request",
    "vehicle.powerStateHeadUnit": "Head unit power state",
    "vehicle.systemTime": "System clock",
    "vehicle.time": "Vehicle clock",
    "vehicle.type": "Vehicle type code",
    "vehicle.unitSpeed": "Speed unit code",
    "vehicle.units": "Unit settings",
    "vehicle.userTimeZone": "Configured time zone",
}

MEDIA_FIELDS = {
    "blurayMemory": "Blu-ray memory",
    "browsingCapabilities": "Browsing capabilities",
    "chapterList": "Chapter list",
    "colorButtonColorList": "Button colours",
    "controlCurrentSource": "Current source control",
    "controlPlayback": "Playback control",
    "coverArt": "Cover image",
    "epgEvent": "Programme guide event",
    "info": "Source information",
    "language": "Language selection",
    "mediabrowsing": "Media browsing",
    "pipSuppress": "Picture-in-picture suppression",
    "playList": "Playlist",
    "playingCapabilities": "Playback capabilities",
    "providerLogo": "Provider logo",
    "random": "Shuffle mode",
    "signalQuality": "Signal quality",
    "stationScan": "Station search",
    "statusCurrentSource": "Current source state",
    "statusMetaInfo": "Media metadata",
    "statusPlayback": "Playback state",
    "subtitle": "Subtitle selection",
    "teletext": "Teletext",
    "videoAngle": "Video angle",
}


def meaning(name: str) -> str | None:
    if name.startswith("entertainment."):
        source, field = name.rsplit(".", 1)
        if field in MEDIA_FIELDS:
            return f"{source}: {MEDIA_FIELDS[field]}"
    if name.startswith("driving.trafficSignInfo") and name[-1].isdigit():
        return f"Traffic sign information, slot {name[-1]}"
    if name.startswith("communication.call") and name[-1].isdigit():
        return f"Call {name[len('communication.call'):-1].lower()}, slot {name[-1]}"
    return MEANINGS.get(name)


def compact(value: object) -> str:
    return json.dumps(value, separators=(",", ":"), allow_nan=False)


def load_catalog(path: Path) -> dict[str, dict]:
    doc = json.loads(path.read_text(encoding="utf-8-sig"))
    if doc["schema"] != "idrive-lab-cds-catalog" or doc["version"] != 1:
        raise ValueError("Unsupported CDS catalog")
    rows = doc["properties"]
    props = {p["propertyName"]: p for p in rows}
    # Pin only reviewed Kit names and string idents. New names require privacy review.
    pairs = sorted((name, p["ident"]) for name, p in props.items())
    if len(rows) != 264 or hashlib.sha256(compact(pairs).encode()).hexdigest() != (
        "05053f5df7ae2f92bec213a0dbc694bebd51558068f1d7d0752070eddcaa5511"
    ):
        raise ValueError("Unexpected Kit names or idents")
    return props


@dataclass(frozen=True)
class Response:
    session: str
    when: datetime
    seq: int
    value: object


def read_responses(examples: Path, catalog: dict[str, dict]) -> dict[str, list[Response]]:
    result = defaultdict(list)
    for session in SESSIONS:
        root = examples / "reference-sessions" / session
        meta = json.loads((root / "metadata.json").read_text(encoding="utf-8-sig"))
        if (meta.get("sessionId") != session.removeprefix("session-")
                or meta.get("linkProfile") != "vehicle-bmw" or meta["headUnit"]["evidence"] != "OBSERVED"):
            raise ValueError("Unverified vehicle session")
        with (root / "cds.jsonl").open(encoding="utf-8-sig") as events:
            for line in events:
                if not line.strip():
                    continue
                row = json.loads(line)
                sem = row.get("semantic") or {}
                name = sem.get("propertyName")
                if (row.get("name") != "cds_onPropertyChangedEvent"
                        or row.get("direction") != "HU_TO_PHONE"
                        or sem.get("outcome") != "RESPONSE" or name not in catalog):
                    continue
                when = datetime.fromisoformat(row["timestamp"].replace("Z", "+00:00"))
                if when.tzinfo is None:
                    raise ValueError("Missing response UTC offset")
                raw = next((sem[k] for k in ("propertyValue", "jsonValue", "value") if k in sem), None)
                if isinstance(raw, str):
                    try:
                        raw = json.loads(raw)
                    except json.JSONDecodeError:
                        pass  # Compare the whole non-JSON string, never publish it.
                result[name].append(Response(session, when.astimezone(timezone.utc), int(row["seq"]), raw))
    return result


def observations(samples: list[Response]) -> dict:
    # Equal timestamps often include paired events from a single packet.
    # Compare before redaction; object order is irrelevant, list order and types matter.
    values = {json.dumps(s.value, sort_keys=True, allow_nan=False) for s in samples}
    instants = {(s.session, s.when) for s in samples}
    if not samples:
        state = "UNOBSERVED"
    elif len(values) > 1:
        state = "DIFFERENT_VALUES_OBSERVED"
    elif len(instants) == 1:
        state = "ONE_INSTANT_ONLY"
    else:
        state = "UNCHANGED_IN_SAMPLE"
    return {
        "constancy": state,
        "responseCounts": dict(Counter(s.session for s in samples)),
        "sampleInstants": len(instants),
        "distinctValues": len(values),
    }


def safe_measurement(name: str, value: object) -> bool:
    if not isinstance(value, dict):
        return False
    if set(value) == {"error"}:
        return type(value["error"]) is int and value["error"] in (400, 401)
    field = "laneBoundariesFrontLowFrq" if name == "driving.laneBoundariesLoFrq" else name.split(".")[-1]
    if set(value) != {field}:
        return False
    if name in SCALARS:
        leaves = [value[field]]
    elif name in STRUCTURES:
        obj = value[field]
        if not isinstance(obj, dict) or set(obj) != set(STRUCTURES[name].split()):
            return False
        leaves = obj.values()
    else:
        return False
    return all(type(x) in (int, float, bool) and abs(x) < 1_000_000 and math.isfinite(x) for x in leaves)


def model(name: str, kind: str, example: str, latest: Response | None) -> tuple[str, str]:
    if kind == "OPEN":
        return "SYNTHETIC_OPEN", "{}"
    if example == "[redigiert]":
        # {} is a SENTINEL in the iDriveLab classifier, not a generic VALUE.
        return "SYNTHETIC_REDACTED", compact({"redacted": True} if kind == "VALUE" else {})
    if kind == "EMPTY":
        if latest is None or latest.value not in ("", None):
            raise ValueError("Expected empty response")
        return "EMPTY_AS_JSON", compact(latest.value)
    try:
        value = json.loads(example)
    except json.JSONDecodeError:
        return "SYNTHETIC_UNSAFE", "{}"
    if not safe_measurement(name, value):
        return "SYNTHETIC_UNSAFE", "{}"
    if latest is None or compact(value) != compact(latest.value):
        raise ValueError("Catalog measurement differs from latest response")
    return "OBSERVED_SNAPSHOT", compact(value)


def build_profile(examples: Path) -> dict:
    catalog = load_catalog(examples / "cds-property-catalog.json")
    responses = read_responses(examples, catalog)
    properties = {}
    for name, row in sorted(catalog.items()):
        samples = responses.get(name, [])
        latest = max(samples, key=lambda s: (s.when, s.seq), default=None)
        session = latest.session if latest else None
        kind = row["measuredClass"]
        if (kind not in CLASSES or (kind == "OPEN") != (latest is None)
                or row["measuredSource"] != session
                or row["measuredOutcome"] != ("RESPONSE" if latest else "OPEN")):
            raise ValueError("Catalog and reference session provenance disagree")
        modeling, wire = model(name, kind, row["measuredExample"], latest)
        properties[name] = {
            "ident": row["ident"],
            "propertyValue": wire,
            "valueClass": kind,
            "meaning": meaning(name),
            "sourceSession": session,
            "origin": "f20-field" if session else "desk",
            "sourceContext": SESSIONS.get(session, "Kit catalog / no observed RESPONSE"),
            "evidence": "OBSERVED_RESPONSE" if latest else "CATALOG_ONLY",
            "modeling": modeling,
            **observations(samples),
        }
    return {
        "schema": "idrivesim-cds-profile",
        "schemaVersion": 1,
        "label": "f20-tunnel-20261216",
        "origin": "f20-field",
        "source": "iDriveLab docs/examples/cds-property-catalog.json + reference-sessions",
        "meaningScope": "Descriptive labels based on Kit names and known fields; null if unclear. "
                        "Not a verified decoding of units, payloads or enumerations.",
        "evidenceScope": "Observed BMW session metadata; latest HU_TO_PHONE RESPONSE by UTC and seq. "
                         "Constancy describes only these samples, not independent trials or a vehicle invariant.",
        "classScope": "Catalog classes precede modeling. ERROR includes nested error fields. "
                      "SENTINEL is heuristic. OPEN does not establish placeholder or unsupported status.",
        "properties": properties,
    }


def render(profile: dict) -> bytes:
    return (json.dumps(profile, indent=2, allow_nan=False) + "\n").encode("utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--examples", type=Path, default=EXAMPLES)
    parser.add_argument("--candidate", action="store_true", help="Create a separate review copy, never overwrite")
    args = parser.parse_args()
    profile = build_profile(args.examples)
    if args.candidate:
        target = REPO / "artifacts/review" / OUTPUT.name
        target.parent.mkdir(parents=True, exist_ok=True)
        with target.open("xb") as stream:
            stream.write(render(profile))
    elif not OUTPUT.exists() or OUTPUT.read_bytes() != render(profile):
        raise SystemExit("Missing or changed CDS catalog; manual review required")
    for field in ("valueClass", "modeling", "constancy"):
        print(field, dict(Counter(p[field] for p in profile["properties"].values())))


if __name__ == "__main__":
    main()
