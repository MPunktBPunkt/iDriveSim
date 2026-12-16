#!/usr/bin/env python3
"""Merge iDriveLab cds-property-catalog.json into fixtures/bmw/f20-hs/cds_property_idents.json."""
from __future__ import annotations

import argparse
import json
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--catalog",
        type=Path,
        default=Path.home() / "projects/idrivelab/docs/examples/cds-property-catalog.json",
        help="iDriveLab CDS catalog JSON",
    )
    parser.add_argument(
        "--out",
        type=Path,
        default=Path(__file__).resolve().parents[1] / "fixtures/bmw/f20-hs/cds_property_idents.json",
    )
    args = parser.parse_args()

    catalog = json.loads(args.catalog.read_text(encoding="utf-8"))
    props = catalog.get("properties", [])
    idents: dict[str, str] = {}
    for row in props:
        name = row.get("propertyName")
        ident = row.get("ident")
        if name and ident is not None:
            idents[name] = str(ident)

    existing: dict[str, str] = {}
    if args.out.is_file():
        doc = json.loads(args.out.read_text(encoding="utf-8"))
        existing = {k: str(v) for k, v in doc.get("idents", {}).items()}

    merged = {**existing, **idents}
    out_doc = {
        "schema": "idrivesim-cds-property-idents",
        "schemaVersion": 1,
        "source": f"merged: {args.catalog.name} + prior idents",
        "idents": dict(sorted(merged.items())),
    }
    args.out.write_text(json.dumps(out_doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Wrote {len(merged)} idents to {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())