#!/usr/bin/env python3
"""Merge iDriveLab session cds.jsonl into an idrivesim-cds-profile JSON file."""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

SCHEMA = "idrivesim-cds-profile"
SCHEMA_VERSION = 1


def load_idents(repo_root: Path) -> dict[str, str]:
    path = repo_root / "fixtures/bmw/f20-hs/cds_property_idents.json"
    if not path.is_file():
        return {}
    doc = json.loads(path.read_text(encoding="utf-8"))
    return {str(k): str(v) for k, v in doc.get("idents", {}).items()}


def merge_session(
    cds_jsonl: Path,
    *,
    evidence_allow: set[str] | None,
) -> dict[str, dict]:
    """Last cds_onPropertyChangedEvent per propertyName with propertyValue."""
    if evidence_allow is None:
        evidence_allow = {"OBSERVED", "SIMULATOR", "UNVERIFIED"}

    latest: dict[str, dict] = {}
    for line in cds_jsonl.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line:
            continue
        try:
            row = json.loads(line)
        except json.JSONDecodeError:
            continue
        if row.get("name") != "cds_onPropertyChangedEvent":
            continue
        if row.get("direction") != "HU_TO_PHONE":
            continue
        ev = row.get("evidence", "UNKNOWN")
        if ev not in evidence_allow:
            continue
        sem = row.get("semantic") or {}
        name = sem.get("propertyName")
        value = sem.get("propertyValue")
        if not name or value is None:
            continue
        ident = sem.get("ident")
        entry: dict = {"propertyValue": value}
        if ident and str(ident) != "0":
            entry["ident"] = str(ident)
        latest[name] = entry
    return latest


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "session_dir",
        type=Path,
        help="iDriveLab session directory (contains cds.jsonl)",
    )
    parser.add_argument(
        "-o",
        "--output",
        type=Path,
        help="Write profile JSON (default: stdout)",
    )
    parser.add_argument(
        "--base",
        type=Path,
        help="Existing profile to merge into (properties replaced/added)",
    )
    parser.add_argument(
        "--repo",
        type=Path,
        default=Path(__file__).resolve().parents[1],
        help="iDriveSim repo root for cds_property_idents.json",
    )
    parser.add_argument(
        "--label",
        default="",
        help="Profile label field",
    )
    parser.add_argument(
        "--simulator-only",
        action="store_true",
        help="Also accept evidence=SIMULATOR (default: skip for F20 imports)",
    )
    args = parser.parse_args()

    cds_path = args.session_dir / "cds.jsonl"
    if not cds_path.is_file():
        print(f"error: missing {cds_path}", file=sys.stderr)
        return 1

    evidence_allow = {"OBSERVED", "UNVERIFIED"}
    if args.simulator_only:
        evidence_allow.add("SIMULATOR")

    props = merge_session(cds_path, evidence_allow=evidence_allow)
    idents = load_idents(args.repo)
    for name, entry in props.items():
        if "ident" not in entry and name in idents:
            entry["ident"] = idents[name]

    if args.base and args.base.is_file():
        doc = json.loads(args.base.read_text(encoding="utf-8"))
        base_props = doc.get("properties") or {}
        base_props.update(props)
        props = base_props
        label = doc.get("label") or args.label or args.session_dir.name
        source = doc.get("source") or f"merged from {args.session_dir.name}"
    else:
        label = args.label or args.session_dir.name
        source = f"iDriveLab session {args.session_dir.name} ({cds_path.name})"

    out_doc = {
        "schema": SCHEMA,
        "schemaVersion": SCHEMA_VERSION,
        "label": label,
        "source": source,
        "properties": props,
    }
    text = json.dumps(out_doc, indent=2, ensure_ascii=False) + "\n"

    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(text, encoding="utf-8")
        print(f"wrote {args.output} ({len(props)} properties)", file=sys.stderr)
    else:
        sys.stdout.write(text)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())