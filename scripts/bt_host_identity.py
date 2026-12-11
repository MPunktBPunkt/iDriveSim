#!/usr/bin/env python3
"""Find a Bluetooth adapter by BD_ADDR and pin its Class of Device.

USB port, hci index, and /dev/bus/usb/N/N change when a stick is moved.
The address does not. This script is the host-side check for that rule.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

DEFAULT_CLASS = "0x340408"
DEFAULT_NAME = "BMW 38304"
ADDRESS_RE = re.compile(r"^[0-9A-F]{2}(:[0-9A-F]{2}){5}$")
CLASS_VALUE_RE = re.compile(r"^0x[0-9A-Fa-f]{1,6}$")
NAME_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}$")
PRIMARY_RE = re.compile(r"^hci(\d+):\s+Primary controller\s*$")
OTHER_HCI_RE = re.compile(r"^hci(\d+):")
ADDR_RE = re.compile(r"\baddr ([0-9A-Fa-f:]{17})\b")
CLASS_RE = re.compile(r"\bclass (0x[0-9A-Fa-f]+)\b")
ADAPTER_NAME_RE = re.compile(r"^\tname (.*)$")
SETTINGS_RE = re.compile(r"^\tcurrent settings: (.*)$")
USB_PORT_RE = re.compile(r"/(\d+-\d+(?:\.\d+)*)/\1:1\.\d+/")


def normalize_class(value: str) -> str:
    return f"0x{int(value, 0):06x}"


def parse_btmgmt_info(text: str) -> list[dict]:
    """Controllers from `btmgmt info`. Ignores the later configuration block."""
    adapters: list[dict] = []
    current: dict | None = None
    for line in text.splitlines():
        primary = PRIMARY_RE.match(line)
        if primary:
            if current is not None:
                adapters.append(current)
            current = {
                "index": int(primary.group(1)),
                "address": "",
                "name": "",
                "deviceClass": "",
                "powered": False,
            }
            continue
        if current is None:
            continue
        if OTHER_HCI_RE.match(line):
            adapters.append(current)
            current = None
            continue
        addr = ADDR_RE.search(line)
        if addr and not current["address"]:
            current["address"] = addr.group(1).upper()
        device_class = CLASS_RE.search(line)
        if device_class and not current["deviceClass"]:
            current["deviceClass"] = normalize_class(device_class.group(1))
        adapter_name = ADAPTER_NAME_RE.match(line)
        if adapter_name:
            current["name"] = adapter_name.group(1).strip()
        settings = SETTINGS_RE.match(line)
        if settings:
            current["powered"] = "powered" in settings.group(1).split()
    if current is not None:
        adapters.append(current)
    return adapters


def usb_port_from_sysfs(target: str) -> str:
    match = USB_PORT_RE.search(target)
    return match.group(1) if match else ""


def usb_port(index: int) -> str:
    link = Path(f"/sys/class/bluetooth/hci{index}")
    try:
        return usb_port_from_sysfs(os.path.realpath(link))
    except OSError:
        return ""


def serial_devices() -> list[dict]:
    root = Path("/dev/serial/by-id")
    if not root.is_dir():
        return []
    found = []
    for entry in sorted(root.iterdir()):
        try:
            tty = os.path.basename(os.path.realpath(entry))
        except OSError:
            tty = ""
        found.append({"id": entry.name, "tty": tty})
    return found


def read_btmgmt_info() -> str:
    proc = subprocess.run(
        ["timeout", "4", "btmgmt", "--timeout", "3", "info"],
        check=False,
        capture_output=True,
        text=True,
    )
    text = proc.stdout or ""
    if "Primary controller" not in text:
        text = text + (proc.stderr or "")
    return text


def bridge_state() -> str:
    proc = subprocess.run(
        ["systemctl", "is-active", "idrivesim-rfcomm-bridge.service"],
        check=False,
        capture_output=True,
        text=True,
    )
    return (proc.stdout or "unknown").strip() or "unknown"


def build_report(adapter: str, device_class: str, name: str, info_text: str, bridge: str, serial: list[dict]) -> dict:
    expected = normalize_class(device_class)
    adapters = parse_btmgmt_info(info_text)
    for item in adapters:
        item["usbPort"] = usb_port(item["index"]) if Path("/sys/class/bluetooth").exists() else item.get("usbPort", "")
        item["selected"] = bool(adapter) and item["address"] == adapter
        item["classOk"] = item["deviceClass"] == expected if item["deviceClass"] else False
        item["nameOk"] = item["name"] == name if name else True
    selected = next((item for item in adapters if item["selected"]), None)
    report = {
        "ok": bool(selected and selected["classOk"] and selected["nameOk"]),
        "configuredAddress": adapter,
        "expectedClass": expected,
        "expectedName": name,
        "selectedPresent": selected is not None,
        "bridge": bridge,
        "adapters": adapters,
        "serial": serial,
    }
    report["summary"] = summarize(report)
    return report


def summarize(report: dict) -> str:
    if not report["configuredAddress"]:
        return "Keine Adresse konfiguriert (BT_ADAPTER)"
    if not report["selectedPresent"]:
        return f"{report['configuredAddress']} nicht am Host"
    selected = next(item for item in report["adapters"] if item["selected"])
    if selected["classOk"] and selected["nameOk"]:
        return f"bereit · {selected['address']} · hci{selected['index']}"
    parts = []
    if not selected["classOk"]:
        parts.append(f"Klasse {selected['deviceClass'] or '—'} statt {report['expectedClass']}")
    if not selected["nameOk"]:
        parts.append(f"Name {selected['name'] or '—'} statt {report['expectedName']}")
    return " · ".join(parts)


def scan(adapter: str, device_class: str, name: str) -> dict:
    return build_report(adapter, device_class, name, read_btmgmt_info(), bridge_state(), serial_devices())


def pin(adapter: str, device_class: str, name: str, wait: int) -> dict:
    if not adapter:
        report = scan("", device_class, name)
        report["ok"] = False
        report["error"] = "pin braucht eine Bluetooth-Adresse"
        report["summary"] = report["error"]
        return report

    deadline = time.time() + max(0, wait)
    index = None
    while True:
        found = parse_btmgmt_info(read_btmgmt_info())
        match = next((item for item in found if item["address"] == adapter), None)
        if match is not None:
            index = match["index"]
            break
        if time.time() >= deadline:
            report = scan(adapter, device_class, name)
            report["ok"] = False
            report["error"] = f"{adapter} nicht am Host"
            report["summary"] = report["error"]
            return report
        time.sleep(1)

    expected = normalize_class(device_class)
    proc = subprocess.run(
        ["hciconfig", f"hci{index}", "class", expected],
        check=False,
        capture_output=True,
        text=True,
    )
    if proc.returncode != 0:
        report = scan(adapter, device_class, name)
        report["ok"] = False
        report["error"] = (proc.stderr or proc.stdout or "hciconfig class failed").strip()
        report["summary"] = report["error"]
        return report
    if name:
        named = subprocess.run(
            ["hciconfig", f"hci{index}", "name", name],
            check=False,
            capture_output=True,
            text=True,
        )
        if named.returncode != 0:
            report = scan(adapter, device_class, name)
            report["ok"] = False
            report["error"] = (named.stderr or named.stdout or "hciconfig name failed").strip()
            report["summary"] = report["error"]
            return report
    visible = publish_adapter(index, name)
    if visible:
        report = scan(adapter, device_class, name)
        report["ok"] = False
        report["error"] = visible
        report["summary"] = visible
        return report
    return scan(adapter, device_class, name)


def publish_adapter(index: int, name: str) -> str | None:
    """Make the HU visible. hci index only chooses the adapter we already matched by address."""
    path = f"/org/bluez/hci{index}"
    commands = [
        ("Powered", "b", "true"),
        ("Alias", "s", name or DEFAULT_NAME),
        ("Discoverable", "b", "true"),
        ("DiscoverableTimeout", "u", "0"),
        ("Pairable", "b", "true"),
        ("PairableTimeout", "u", "0"),
    ]
    for prop, kind, value in commands:
        proc = subprocess.run(
            ["busctl", "set-property", "org.bluez", path, "org.bluez.Adapter1", prop, kind, value],
            check=False,
            capture_output=True,
            text=True,
        )
        if proc.returncode != 0:
            return (proc.stderr or proc.stdout or f"busctl {prop} failed").strip()
    return None


def emit(report: dict) -> int:
    json.dump(report, sys.stdout, ensure_ascii=False, indent=2)
    sys.stdout.write("\n")
    return 0 if report.get("ok") else 2


def self_test() -> int:
    sample = (
        "Index list with 2 items\n"
        "hci1:\tPrimary controller\n"
        "\taddr 00:1A:7D:DA:71:02 version 6 manufacturer 10 class 0x400104\n"
        "\tcurrent settings: powered connectable discoverable ssp br/edr le secure-conn \n"
        "\tname BMW 38304\n"
        "\tshort name \n"
        "hci0:\tPrimary controller\n"
        "\taddr C0:B8:83:34:F4:62 version 10 manufacturer 2 class 0x400104\n"
        "\tcurrent settings: powered ssp br/edr le secure-conn wide-band-speech \n"
        "\tname A122-BLE1M\n"
        "\tshort name \n"
        "hci0:\tConfiguration options\n"
        "\tsupported options: public-address \n"
        "\tmissing options: \n"
    )
    adapters = parse_btmgmt_info(sample)
    assert [item["index"] for item in adapters] == [1, 0], adapters
    assert adapters[0]["address"] == "00:1A:7D:DA:71:02"
    assert adapters[0]["name"] == "BMW 38304"
    assert adapters[0]["deviceClass"] == "0x400104"
    assert adapters[1]["name"] == "A122-BLE1M"
    assert adapters[1]["powered"] is True
    moved = "/sys/devices/pci0000:00/0000:00:08.1/0000:04:00.3/usb2/2-3/2-3.3/2-3.3.3/2-3.3.3:1.0/bluetooth/hci1"
    previous = "/sys/devices/pci0000:00/usb2/2-3/2-3.1/2-3.1.3/2-3.1.3:1.0/bluetooth/hci1"
    assert usb_port_from_sysfs(moved) == "2-3.3.3", usb_port_from_sysfs(moved)
    assert usb_port_from_sysfs(previous) == "2-3.1.3"
    report = build_report(
        "00:1A:7D:DA:71:02",
        DEFAULT_CLASS,
        DEFAULT_NAME,
        sample,
        "active",
        [{"id": "usb-example", "tty": "ttyACM0"}],
    )
    assert report["selectedPresent"] is True
    assert report["ok"] is False
    assert "0x340408" in report["summary"]
    ready_text = sample.replace("class 0x400104", "class 0x340408", 1)
    ready_report = build_report("00:1A:7D:DA:71:02", DEFAULT_CLASS, DEFAULT_NAME, ready_text, "active", [])
    assert ready_report["ok"] is True, ready_report
    assert ready_report["summary"].startswith("bereit")
    assert normalize_class("0x340408") == "0x340408"
    print("self-test ok")
    return 0


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Identify a Bluetooth adapter by address and pin its class.")
    parser.add_argument("command", choices=("scan", "pin", "self-test"))
    parser.add_argument("--adapter", default=os.environ.get("BT_ADAPTER", ""))
    parser.add_argument("--class", dest="device_class", default=os.environ.get("HU_COD", DEFAULT_CLASS))
    parser.add_argument("--name", default=os.environ.get("HU_ALIAS", DEFAULT_NAME))
    parser.add_argument("--wait", type=int, default=8)
    return parser.parse_args(argv)


def validate(args: argparse.Namespace) -> dict | None:
    address = (args.adapter or "").strip().upper()
    args.adapter = address
    if address and not ADDRESS_RE.match(address):
        return {"ok": False, "error": f"Adresse ungültig: {address}", "summary": "Adresse ungültig",
                "configuredAddress": address, "adapters": [], "serial": [], "selectedPresent": False}
    if not CLASS_VALUE_RE.match(args.device_class or ""):
        return {"ok": False, "error": f"Klasse ungültig: {args.device_class}", "summary": "Klasse ungültig",
                "configuredAddress": address, "adapters": [], "serial": [], "selectedPresent": False}
    if args.name and not NAME_RE.match(args.name):
        return {"ok": False, "error": "Name ungültig", "summary": "Name ungültig",
                "configuredAddress": address, "adapters": [], "serial": [], "selectedPresent": False}
    return None


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    if args.command == "self-test":
        return self_test()
    invalid = validate(args)
    if invalid is not None:
        return emit(invalid)
    if args.command == "scan":
        return emit(scan(args.adapter, args.device_class, args.name))
    return emit(pin(args.adapter, args.device_class, args.name, args.wait))


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except AssertionError as exc:
        print(f"self-test failed: {exc}", file=sys.stderr)
        raise SystemExit(1)
