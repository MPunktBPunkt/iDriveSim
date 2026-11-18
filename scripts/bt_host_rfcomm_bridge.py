#!/usr/bin/env python3
"""RFCOMM ↔ TCP bridge for iDriveSim (runs on BlueZ host).

LXC Cursor cannot open AF_BLUETOOTH. This process:
  1. Listens TCP on 127.0.0.1:38306 for iDriveSim (via SSH -L)
  2. Listens RFCOMM on a host adapter/channel for the phone
  3. Pipes bytes when both sides are connected

Default channel 6 = F20 BCL (MEASURED). Prefer a dedicated adapter.
"""

from __future__ import annotations

import argparse
import json
import select
import signal
import socket
import subprocess
import threading
import time
from typing import Optional

SPP_UUID = "00001101-0000-1000-8000-00805f9b34fb"


def log(event: str, **fields) -> None:
    print(json.dumps({"ts": time.time(), "event": event, **fields}, separators=(",", ":")), flush=True)


def list_controllers() -> list[str]:
    try:
        out = subprocess.check_output(["bluetoothctl", "list"], text=True, timeout=10)
    except (OSError, subprocess.SubprocessError):
        return []
    addrs: list[str] = []
    for line in out.splitlines():
        parts = line.split()
        if len(parts) >= 2 and parts[0] == "Controller":
            addrs.append(parts[1].upper())
    return addrs


def ensure_sdp(channel: int) -> dict:
    """Legacy sdptool often fails on modern BlueZ (no SDP unix socket).

    Full SPP advertisement needs org.bluez.ProfileManager1 (may conflict with
    existing bt-analyzer Dummy-HU 0x1101 registration). Documented as optional.
    """
    try:
        p = subprocess.run(
            ["sdptool", "add", f"--channel={channel}", "SP"],
            capture_output=True,
            text=True,
            timeout=15,
        )
        if p.returncode == 0:
            return {
                "ok": True,
                "method": "sdptool",
                "channel": channel,
                "uuid": SPP_UUID,
                "stdout": (p.stdout or "").strip(),
            }
        # Probe dbus ProfileManager availability without registering (avoid fighting labs).
        try:
            import dbus  # type: ignore

            bus = dbus.SystemBus()
            bus.get_object("org.bluez", "/org/bluez")
            dbus_ok = True
        except Exception as exc:  # noqa: BLE001
            dbus_ok = False
            dbus_err = str(exc)
        else:
            dbus_err = None
        return {
            "ok": False,
            "method": "sdptool",
            "channel": channel,
            "uuid": SPP_UUID,
            "stderr": (p.stderr or "").strip() or (p.stdout or "").strip(),
            "bluez_dbus": dbus_ok,
            "bluez_dbus_error": dbus_err,
            "note": "Use known RFCOMM channel 6; ProfileManager SPP register deferred to avoid lab conflicts",
        }
    except (OSError, subprocess.SubprocessError) as exc:
        return {"ok": False, "error": str(exc), "channel": channel}


def pipe_sockets(a: socket.socket, b: socket.socket) -> None:
    sockets = [a, b]
    try:
        while True:
            r, _, x = select.select(sockets, [], sockets, 60.0)
            if x:
                break
            if not r:
                # idle keep-alive window; continue waiting
                continue
            for src in r:
                dst = b if src is a else a
                try:
                    data = src.recv(8192)
                except OSError:
                    return
                if not data:
                    return
                try:
                    dst.sendall(data)
                except OSError:
                    return
    finally:
        log("pipe_closed")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--adapter", default="")
    ap.add_argument("--channel", type=int, default=6)
    ap.add_argument("--tcp-host", default="127.0.0.1")
    ap.add_argument("--tcp-port", type=int, default=38306)
    ap.add_argument("--sdp", action="store_true")
    args = ap.parse_args()

    adapter = (args.adapter or "").upper()
    if not adapter:
        ctrls = list_controllers()
        if not ctrls:
            log("fatal", error="no_controllers")
            return 2
        adapter = ctrls[0]
        log("adapter_selected", adapter=adapter, candidates=ctrls)

    if args.sdp:
        log("sdp_add", **ensure_sdp(args.channel))

    stop = threading.Event()

    def _stop(*_a):
        log("stopping")
        stop.set()

    signal.signal(signal.SIGINT, _stop)
    signal.signal(signal.SIGTERM, _stop)

    tcp_server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    tcp_server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    tcp_server.bind((args.tcp_host, args.tcp_port))
    tcp_server.listen(1)
    tcp_server.settimeout(1.0)
    log("tcp_listen", host=args.tcp_host, port=args.tcp_port)

    while not stop.is_set():
        # Wait for iDriveSim TCP client first (stable ownership of session)
        client: Optional[socket.socket] = None
        while not stop.is_set() and client is None:
            try:
                client, caddr = tcp_server.accept()
                log("tcp_client_connected", peer=str(caddr))
            except socket.timeout:
                continue
            except OSError as exc:
                log("tcp_accept_error", error=str(exc))
                time.sleep(1)
                continue

        if stop.is_set() or client is None:
            break

        rf = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
        try:
            rf.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            rf.bind((adapter, args.channel))
            rf.listen(1)
            rf.settimeout(1.0)
            log("rfcomm_listen", adapter=adapter, channel=args.channel)

            conn = None
            while not stop.is_set():
                # Detect TCP client drop while waiting for phone
                client.settimeout(0.0)
                try:
                    peek = client.recv(1, socket.MSG_PEEK)
                    if peek == b"":
                        log("tcp_client_gone_before_rfcomm")
                        break
                except BlockingIOError:
                    pass
                except OSError:
                    log("tcp_client_gone_before_rfcomm")
                    break
                finally:
                    try:
                        client.settimeout(None)
                    except OSError:
                        pass

                try:
                    conn, addr = rf.accept()
                    log("rfcomm_connected", peer=str(addr))
                    break
                except socket.timeout:
                    continue
                except OSError as exc:
                    log("rfcomm_accept_error", error=str(exc))
                    break

            if conn is not None:
                pipe_sockets(conn, client)
                try:
                    conn.close()
                except OSError:
                    pass
        except OSError as exc:
            log("rfcomm_listen_error", error=str(exc))
            try:
                client.sendall(b"")  # nudge
            except OSError:
                pass
            time.sleep(1.0)
        finally:
            try:
                rf.close()
            except OSError:
                pass
            try:
                client.close()
            except OSError:
                pass
            log("session_finished")

    try:
        tcp_server.close()
    except OSError:
        pass
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
