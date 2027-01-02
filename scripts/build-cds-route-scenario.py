#!/usr/bin/env python3
"""Build a CDS nav scenario snippet from a Valhalla/GPX route file (local lab use)."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path


def polyline_decode(encoded: str, precision: int = 6) -> list[tuple[float, float]]:
    coords: list[tuple[float, float]] = []
    index, lat, lng = 0, 0, 0
    factor = 10**precision
    while index < len(encoded):
        for conv in (lat, lng):
            shift, result = 0, 0
            while True:
                b = ord(encoded[index]) - 63
                index += 1
                result |= (b & 0x1F) << shift
                shift += 5
                if b < 0x20:
                    break
            if conv is lat:
                lat += ~(result >> 1) if result & 1 else (result >> 1)
            else:
                lng += ~(result >> 1) if result & 1 else (result >> 1)
        coords.append((lat / factor, lng / factor))
    return coords


def load_gpx(path: Path) -> list[dict]:
    import xml.etree.ElementTree as ET

    ns = {"m": "http://www.topografix.com/GPX/1/1"}
    root = ET.parse(path).getroot()
    pts = []
    for trkpt in root.findall(".//m:trkpt", ns):
        pts.append({"lat": float(trkpt.get("lat")), "lon": float(trkpt.get("lon"))})
    return pts


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path, help="route JSON (Valhalla export) or GPX")
    parser.add_argument("-o", "--output", type=Path, required=True, help="scenario JSON out")
    parser.add_argument("--name", default="custom-route", help="scenario name")
    args = parser.parse_args()
    if args.input.suffix.lower() == ".gpx":
        points = load_gpx(args.input)
    else:
        data = json.loads(args.input.read_text())
        if "trip" in data:
            shape = data["trip"]["legs"][0]["shape"]
            points = [{"lat": a, "lon": b} for a, b in polyline_decode(shape)]
        else:
            points = data.get("points", [])
    scenario = {
        "source": "SYNTHETIC",
        "scenario": args.name,
        "attribution": "© OpenStreetMap contributors, ODbL",
        "route": {"points": points},
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(scenario, indent=2) + "\n")
    print(f"wrote {args.output} ({len(points)} points)")
    return 0


if __name__ == "__main__":
    sys.exit(main())