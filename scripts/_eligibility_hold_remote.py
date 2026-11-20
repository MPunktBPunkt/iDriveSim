#!/usr/bin/env python3
"""Host-side eligibility hold check (invoked via lab_eligibility_hold.sh)."""
from __future__ import annotations

import argparse
import json
import subprocess
import time


def sh(cmd: str) -> str:
    return subprocess.check_output(cmd, shell=True, text=True).strip()


def aliases() -> list[tuple[str, str]]:
    rows: list[tuple[str, str]] = []
    for line in sh("bluetoothctl list").splitlines():
        parts = line.split(None, 2)
        if len(parts) >= 3 and parts[0] == "Controller":
            rows.append((parts[1], parts[2].replace(" [default]", "").strip()))
    return rows


def cod() -> str:
    return sh("hciconfig hci2 class | awk -F: '/Class:/{print $2; exit}'")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--hold", type=int, default=60)
    ap.add_argument("--alias", default="BMW 38304")
    ap.add_argument("--cod", default="0x340408")
    ap.add_argument("--out", default="/tmp/idrivesim-eligibility-hold.json")
    args = ap.parse_args()
    want_cod = args.cod.lower().replace("0x", "")

    start = time.time()
    samples: list[dict] = []
    bmw_bd = None
    reason = None
    ok = True
    while time.time() - start < args.hold:
        rows = aliases()
        bmw = [r for r in rows if r[1] == args.alias]
        c = cod()
        sample = {"t": round(time.time() - start, 1), "bmw": bmw, "cod": c, "all": rows}
        samples.append(sample)
        if len(bmw) != 1:
            ok, reason = False, f"bmw_count={len(bmw)} at t={sample['t']}"
            break
        if bmw_bd is None:
            bmw_bd = bmw[0][0]
        elif bmw[0][0] != bmw_bd:
            ok, reason = False, f"bmw_bd_flip {bmw_bd}->{bmw[0][0]}"
            break
        if want_cod not in c.lower().replace(" ", "").replace("0x", ""):
            ok, reason = False, f"bad_cod={c}"
            break
        time.sleep(5)

    rows = aliases()
    c = cod()
    samples.append(
        {
            "t": round(time.time() - start, 1),
            "bmw": [r for r in rows if r[1] == args.alias],
            "cod": c,
            "all": rows,
        }
    )
    result = {
        "ok": ok and reason is None,
        "reason": reason,
        "bmw_bd": bmw_bd,
        "samples": len(samples),
        "final": samples[-1],
    }
    with open(args.out, "w", encoding="utf-8") as fh:
        json.dump({"result": result, "samples": samples}, fh, indent=2)
    print(json.dumps(result, indent=2))
    return 0 if result["ok"] else 2


if __name__ == "__main__":
    raise SystemExit(main())
