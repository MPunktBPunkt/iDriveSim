#!/usr/bin/env python3
"""Summarize an iDriveLab session directory for simulator tuning (see docs/IDRIVELAB-SESSION-INBOX.md)."""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
FIELD_CAPS = REPO / "fixtures/b3_gateb_20261121/rhmi/field_capabilities.json"


def load_json(path: Path) -> dict | list | None:
    if not path.is_file():
        return None
    return json.loads(path.read_text(encoding="utf-8"))


def load_jsonl(path: Path) -> list[dict]:
    rows: list[dict] = []
    if not path.is_file():
        return rows
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line:
            continue
        try:
            rows.append(json.loads(line))
        except json.JSONDecodeError:
            continue
    return rows


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("session_dir", type=Path, help="~/idrive-lab/inbox/session-<id>")
    parser.add_argument(
        "--compare-caps",
        action="store_true",
        help="Diff capabilities.json items against field_capabilities.json",
    )
    args = parser.parse_args()
    sd = args.session_dir
    if not (sd / "manifest.json").is_file():
        print(f"error: not a session directory: {sd}", file=sys.stderr)
        return 1

    manifest = load_json(sd / "manifest.json") or {}
    meta = load_json(sd / "metadata.json") or {}
    caps_doc = load_json(sd / "capabilities.json") or {}
    events = load_jsonl(sd / "events.jsonl")
    cds = load_jsonl(sd / "cds.jsonl")

    print(f"Session  {manifest.get('schema', '?')}  state={manifest.get('state')}  id={meta.get('sessionId', sd.name)}")
    print(f"App      {meta.get('appVersion', '?')}  linkProfile={meta.get('linkProfile', '?')}")
    hu = meta.get("headUnit") or {}
    print(f"Peer     {hu.get('model', '?')}  evidence={hu.get('evidence', '?')}")
    bt = meta.get("bluetooth") or {}
    if bt:
        print(f"BT       {bt.get('name')} @ {bt.get('address')} ch={bt.get('channel')}")

    names = Counter(e.get("name") for e in events)
    print(f"\nEvents   {len(events)}  unique names {len(names)}")
    for key in ("sas_certificate", "_result_sas_certificate", "sas_login", "_result_sas_login",
                "rhmi_getCapabilities", "_result_rhmi_getCapabilities", "cds_create", "HANDSHAKE", "INIT"):
        if names.get(key):
            print(f"  {key}: {names[key]}")

    pkt_size = (sd / "packets.bin").stat().st_size if (sd / "packets.bin").is_file() else None
    transport_hints: list[str] = []
    saw_rfcomm = any(
        e.get("name") in ("RFCOMM_OPEN", "INIT", "rfcomm_open") or "rfcomm" in str(e.get("name", "")).lower()
        for e in events
    )
    saw_init = any(e.get("name") == "INIT" for e in events)
    if len(events) <= 3 and not saw_rfcomm and not saw_init:
        transport_hints.append(
            "nur ACL/LOCAL — kein RFCOMM/BCL (packets.bin leer oder klein); iDriveLab konnte den SPP-Socket nicht nutzen"
        )
        transport_hints.append(
            "Android: BMW 38304 muss verbunden sein (nicht nur gekoppelt); BlueZ-Host: /opt/idrivesim/bt_host_a2dp.sh start"
        )
        transport_hints.append(
            "Sim: idrivesim-web.service mit IDRIVESIM_REAL_BT=1, Brücke aktiv (systemctl is-active idrivesim-rfcomm-bridge auf .108)"
        )
        transport_hints.append(
            "MyBMW/AAIdrive nicht parallel auf Kanal 6; nach Fehler 5–10 s warten und erneut verbinden"
        )
    if pkt_size == 0:
        transport_hints.append("packets.bin ist 0 Byte — keine Socket-Bytes aufgezeichnet")
    if transport_hints:
        print("\nTransport / RFCOMM (iDriveSim-Labor):")
        for h in transport_hints:
            print(f"  - {h}")

    bcl_gaps: list[str] = []
    if not any(e.get("direction") == "PHONE_TO_HU" and e.get("name") == "HANDSHAKE" for e in events):
        bcl_gaps.append("no phone HANDSHAKE")
    if not any(e.get("name") == "OPEN" for e in events):
        bcl_gaps.append("no BCL OPEN")
    def _watchdog_seen() -> bool:
        for e in events:
            proto = e.get("protocol") or {}
            if proto.get("port") == "watchdog":
                return True
            if any("watchdog" in str(v).lower() for v in proto.values()):
                return True
        return False

    if not _watchdog_seen():
        bcl_gaps.append("no watchdog frames decoded")
    if bcl_gaps:
        print("\nBCL gaps (F20 / strict iDriveSim):")
        for g in bcl_gaps:
            print(f"  - {g}")

    cap_count = caps_doc.get("entryCount")
    if cap_count:
        print(f"\nCapabilities  entries={cap_count}  evidence={caps_doc.get('evidence')}  link={caps_doc.get('linkProfile')}")
        rhmi = [e for e in events if e.get("name") == "_result_rhmi_getCapabilities"]
        for e in rhmi:
            body = (e.get("protocol") or {}).get("bodyLength")
            print(f"  wire bodyLength={body} (field reference 5298 / wrapped 5306)")

    props: dict[str, dict] = {}
    for e in cds:
        if e.get("name") != "cds_onPropertyChangedEvent":
            continue
        sem = e.get("semantic") or {}
        name = sem.get("propertyName")
        if not name:
            continue
        props[name] = sem

    if props:
        print(f"\nCDS properties ({len(props)}):")
        for name in sorted(props):
            sem = props[name]
            ident = sem.get("ident", "?")
            val = (sem.get("propertyValue") or "")[:72]
            flag = "PLACEHOLDER" if str(ident) == "0" else "ok"
            print(f"  {name}  ident={ident}  [{flag}]  {val!r}")

    if args.compare_caps and FIELD_CAPS.is_file() and caps_doc.get("items"):
        field = json.loads(FIELD_CAPS.read_text(encoding="utf-8"))
        sim_items = {i["key"]: i["value"] for i in caps_doc["items"]}
        diff = []
        for k, v in field.items():
            if k not in sim_items:
                diff.append(f"missing key {k}")
            elif sim_items[k] != v:
                diff.append(f"{k}: session={sim_items[k]!r} field={v!r}")
        extra = set(sim_items) - set(field)
        print(f"\nCapabilities diff vs field_capabilities.json: {len(diff)} value mismatches, {len(extra)} extra keys")
        for line in diff[:15]:
            print(f"  {line}")
        if len(diff) > 15:
            print(f"  … {len(diff) - 15} more")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())