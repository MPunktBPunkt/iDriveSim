"""Export only the public protocol shape of the two reviewed iDriveLab sessions."""
import argparse
import json
from datetime import datetime
from pathlib import Path
from import_idrivelab_cds_catalog import load_catalog

ROOT = Path(__file__).resolve().parents[1]
SESSIONS = ("20261216-075256", "20261216-080626")
CALLS = {
    "sas_certificate", "sas_login", "cds_create", "cds_getPropertyAsync",
    "cds_addPropertyChangedEventHandler", "am_create", "am_addAppEventHandler",
    "am_registerApp", "rhmi_create", "rhmi_setResource",
}
EVENTS = {"am_onAppEvent", "cds_onPropertyChangedEvent"}


def value_class(value):
    if value is None or value == "":
        return "EMPTY"
    if isinstance(value, dict) and "error" in value:
        return "ERROR"
    if isinstance(value, (dict, list)):
        children = value.values() if isinstance(value, dict) else value
        classes = {value_class(v) for v in children}
        if "ERROR" in classes:
            return "ERROR"
        if not value or "SENTINEL" in classes:
            return "SENTINEL"
    elif value in (-1, 255):
        return "SENTINEL"
    return "VALUE"


def normalize(events, catalog):
    start = None
    for event in events:
        method = event["name"]
        if method in CALLS:
            direction = "PHONE_TO_HU"
        elif method in EVENTS or (method.startswith("_result_") and method[8:] in CALLS):
            direction = "HU_TO_PHONE"
        else:
            continue
        if event["direction"] != direction:
            raise ValueError("Unexpected direction")
        when = datetime.fromisoformat(event["timestamp"].replace("Z", "+00:00"))
        start = start or when
        row = dict(method=method, direction=direction,
                   ms=round((when - start).total_seconds() * 1000, 3))
        fields = event.get("semantic", {})
        if "handle" in fields:
            row["handle"] = int(fields["handle"])
        if method.startswith("_result_") and method.endswith("_create"):
            row["handle"] = int(fields["result"])
        if "exceptionText" in fields:
            if fields["exceptionText"] != "setResource failed.":
                raise ValueError("Unreviewed exception")
            row["outcome"] = "setResource failed."
        if method == "_result_sas_certificate":
            if int(fields["challengeLength"]) != 16:
                raise ValueError("Unexpected challenge length")
            row["outcome"] = "challenge16"
        if method == "_result_sas_login":
            if fields["authOutcome"] != "accepted":
                raise ValueError("Unexpected login outcome")
            row["outcome"] = "accepted"
        if "propertyName" in fields:
            name = fields["propertyName"]
            if name not in catalog or name.lower() == "vehicle.vin":
                raise ValueError("Unreviewed CDS key")
            row["property"] = name
            row["ident"] = str(int(fields["ident"]))
        if method == "cds_onPropertyChangedEvent":
            if fields["outcome"] != "RESPONSE":
                raise ValueError("Unexpected CDS outcome")
            raw = fields["propertyValue"]
            try:
                value = json.loads(raw)
            except json.JSONDecodeError:
                value = raw.strip()
            row["outcome"] = value_class(value)
            if isinstance(value, dict) and value.get("error") in (400, 401):
                row["outcome"] += str(value["error"])
        yield row


def export(examples, output, create=False):
    names = set(load_catalog(examples / "cds-property-catalog.json"))
    if create:
        output.mkdir(parents=True, exist_ok=True)
    for session in SESSIONS:
        folder = examples / "reference-sessions" / f"session-{session}"
        meta = json.loads((folder / "metadata.json").read_text(encoding="utf8"))
        if (meta["sessionId"] != session or meta["linkProfile"] != "vehicle-bmw"
                or meta["headUnit"]["evidence"] != "OBSERVED"):
            raise ValueError("Not an observed vehicle session")
        with (folder / "events.jsonl").open(encoding="utf8") as stream:
            rows = list(normalize(map(json.loads, stream), names))
        header = dict(source=session, origin="f20-field", evidence="CAR_MEASURED", kind="trace")
        target = output / f"f20-tunnel-{session[-6:]}.jsonl"
        data = "".join(json.dumps(row, separators=(",", ":")) + "\n" for row in [header, *rows])
        if create:
            with target.open("x", encoding="utf8", newline="\n") as stream:
                stream.write(data)
        elif not target.exists() or target.read_text(encoding="utf8") != data:
            raise SystemExit(f"{target.name}: missing or changed trace; manual review required")
        print(target.name, len(rows))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("examples", type=Path, help="iDriveLab/docs/examples")
    parser.add_argument("--candidate", action="store_true", help="Create separate review copies, never overwrite")
    args = parser.parse_args()
    export(args.examples, ROOT / ("artifacts/review" if args.candidate else "fixtures/golden"), args.candidate)
