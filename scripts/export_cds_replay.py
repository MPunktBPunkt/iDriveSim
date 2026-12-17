"""Extract only reviewed numeric CDS tracks. Default: compare, never write references."""
import argparse
from datetime import timedelta

import import_idrivelab_cds_catalog as cds

TRACKS = frozenset("""
driving.speedActual driving.gear driving.acceleration driving.brakeContact
driving.steeringWheel engine.RPMSpeed engine.temperature sensors.temperatureExterior
""".split())


def timeline(session, responses):
    rows = []
    for name in TRACKS:
        for sample in responses.get(name, ()):
            if sample.session != session:
                continue
            if not cds.safe_measurement(name, sample.value) or "error" in sample.value:
                raise ValueError(f"Unreviewed payload in {name}; export aborted")
            rows.append((sample.when, sample.seq, name, sample.value))
    if not rows or len({seq for _, seq, _, _ in rows}) != len(rows):
        raise ValueError("Missing samples or ambiguous sequence")
    rows.sort(key=lambda row: (row[0], row[1]))
    start = rows[0][0]
    return [{"us": (when - start) // timedelta(microseconds=1), "property": name, "value": value}
            for when, _, name, value in rows]


def render(rows):
    return "".join(cds.compact(row) + "\n" for row in rows).encode("utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--create", action="store_true", help="Create missing replay files; never overwrite")
    args = parser.parse_args()
    catalog = cds.load_catalog(cds.EXAMPLES / "cds-property-catalog.json")
    responses = cds.read_responses(cds.EXAMPLES, catalog)
    for session in cds.SESSIONS:
        rows = timeline(session, responses)
        target = cds.OUTPUT.parent / f"replay-{session[-6:]}.jsonl"
        data = render(rows)
        if args.create and not target.exists():
            with target.open("xb") as output:
                output.write(data)
        if not target.exists() or target.read_bytes() != data:
            raise SystemExit(f"{session}: missing or changed replay; manual review required")
        print(session, len(rows), "samples,", rows[-1]["us"], "us,", sorted({r["property"] for r in rows}))


if __name__ == "__main__":
    main()
