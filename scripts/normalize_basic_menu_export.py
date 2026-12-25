#!/usr/bin/env python3
"""Export F20 basic-menu JSON snapshots to golden JSONL (no cert bytes, no inbox paths in rows)."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUT = ROOT / "fixtures" / "golden"


def emit_bootstrap(run: dict) -> list[dict]:
    rows: list[dict] = []
    for step in run.get("steps", []):
        op = step["operation"]
        if op.startswith("_result_"):
            continue
        row: dict = {"step": op, "outcome": step.get("outcome", "OK")}
        if resource := step.get("resource"):
            row["resource"] = resource
        rows.append(row)
    return rows


def emit_shell_setdata(run: dict) -> list[dict]:
    seen: set[int] = set()
    rows: list[dict] = []
    for ev in run.get("timeline", []):
        if ev.get("operation") != "rhmi_setData":
            continue
        fields = ev.get("fields") or {}
        raw = fields.get("modelId")
        if raw is None:
            continue
        model = int(raw)
        if model in seen:
            continue
        seen.add(model)
        rows.append(
            {
                "modelId": model,
                "direction": ev.get("direction", "TX"),
                "outcome": "accepted",
            }
        )
    return rows


def write_jsonl(path: Path, header: dict, rows: list[dict], create: bool) -> None:
    data = "\n".join([json.dumps(header, separators=(",", ":"))] + [json.dumps(r, separators=(",", ":")) for r in rows])
    data += "\n"
    if create:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(data, encoding="utf-8", newline="\n")
    elif not path.exists() or path.read_text(encoding="utf-8") != data:
        raise SystemExit(f"{path.name}: fixture drift — re-run with --create after review")
    print(path.name, len(rows), "rows")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export_json", type=Path, help="basic-menu run-*.json from idrive-lab inbox")
    parser.add_argument("--kind", choices=("bootstrap", "shell-setdata"), required=True)
    parser.add_argument("--create", action="store_true", help="Write fixtures (review before commit)")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUT)
    args = parser.parse_args()
    payload = json.loads(args.export_json.read_text(encoding="utf-8"))
    run = payload["runs"][0]
    run_no = int(run["number"])
    header = {
        "source": f"basic-menu-run-{run_no}",
        "run": run_no,
        "origin": "f20-field",
        "evidence": "FIELD_EXPORT",
        "kind": "basic-bootstrap" if args.kind == "bootstrap" else "basic-shell-setdata",
        "profile": run.get("profile", ""),
        "version": run.get("version", ""),
    }
    rows = emit_bootstrap(run) if args.kind == "bootstrap" else emit_shell_setdata(run)
    name = f"basic-id5-run{run_no}-{'etch' if args.kind == 'bootstrap' else 'shell-setdata'}.jsonl"
    write_jsonl(args.output / name, header, rows, args.create)
    return 0


if __name__ == "__main__":
    sys.exit(main())