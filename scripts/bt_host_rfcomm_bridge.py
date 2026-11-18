#!/usr/bin/env python3
"""RFCOMM/TCP ↔ HU-TCP bridge for iDriveSim (runs on BlueZ host).

LXC Cursor cannot open AF_BLUETOOTH. This process:
  1. Listens TCP on 127.0.0.1:38306 for iDriveSim (via SSH -L)
  2. Waits for a phone peer via either:
       - RFCOMM on adapter/channel (real phone), or
       - optional phone TCP port (lab fake phone / smoke)
  3. Pipes bytes when both sides are connected

Default channel 6 = F20 BCL (MEASURED).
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
    try:
        p = subprocess.run(
            ["sdptool", "add", f"--channel={channel}", "SP"],
            capture_output=True,
            text=True,
            timeout=15,
        )
        if p.returncode == 0:
            return {"ok": True, "method": "sdptool", "channel": channel, "uuid": SPP_UUID}
        try:
            import dbus  # type: ignore

            bus = dbus.SystemBus()
            bus.get_object("org.bluez", "/org/bluez")
            dbus_ok = True
            dbus_err = None
        except Exception as exc:  # noqa: BLE001
            dbus_ok = False
            dbus_err = str(exc)
        return {
            "ok": False,
            "method": "sdptool",
            "channel": channel,
            "uuid": SPP_UUID,
            "stderr": (p.stderr or "").strip(),
            "bluez_dbus": dbus_ok,
            "bluez_dbus_error": dbus_err,
            "note": "Known RFCOMM channel 6; ProfileManager SPP deferred to avoid lab conflicts",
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


def tcp_client_alive(client: socket.socket) -> bool:
    client.settimeout(0.0)
    try:
        peek = client.recv(1, socket.MSG_PEEK)
        return peek != b""
    except BlockingIOError:
        return True
    except OSError:
        return False
    finally:
        try:
            client.settimeout(None)
        except OSError:
            pass


def accept_phone_peer(
    *,
    adapter: str,
    channel: int,
    phone_tcp_host: str,
    phone_tcp_port: int,
    client: socket.socket,
    stop: threading.Event,
) -> tuple[Optional[socket.socket], Optional[str]]:
    """Accept either RFCOMM or optional phone-TCP. Returns (conn, kind)."""
    listeners: list[socket.socket] = []
    kinds: dict[int, str] = {}

    rf = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
    rf.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    rf.bind((adapter, channel))
    rf.listen(1)
    rf.settimeout(1.0)
    listeners.append(rf)
    kinds[rf.fileno()] = "rfcomm"
    log("rfcomm_listen", adapter=adapter, channel=channel)

    phone_tcp: Optional[socket.socket] = None
    if phone_tcp_port > 0:
        phone_tcp = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        phone_tcp.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        phone_tcp.bind((phone_tcp_host, phone_tcp_port))
        phone_tcp.listen(1)
        phone_tcp.settimeout(1.0)
        listeners.append(phone_tcp)
        kinds[phone_tcp.fileno()] = "phone-tcp"
        log("phone_tcp_listen", host=phone_tcp_host, port=phone_tcp_port)

    try:
        while not stop.is_set():
            if not tcp_client_alive(client):
                log("tcp_client_gone_before_phone")
                return None, None

            readable: list[socket.socket] = []
            try:
                readable, _, _ = select.select(listeners, [], [], 1.0)
            except OSError as exc:
                log("select_error", error=str(exc))
                return None, None

            for sock in readable:
                kind = kinds.get(sock.fileno(), "unknown")
                try:
                    conn, addr = sock.accept()
                except OSError as exc:
                    log("phone_accept_error", kind=kind, error=str(exc))
                    continue
                log("phone_connected", kind=kind, peer=str(addr))
                return conn, kind

        return None, None
    finally:
        for sock in listeners:
            try:
                sock.close()
            except OSError:
                pass


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--adapter", default="")
    ap.add_argument("--channel", type=int, default=6)
    ap.add_argument("--tcp-host", default="127.0.0.1")
    ap.add_argument("--tcp-port", type=int, default=38306)
    ap.add_argument(
        "--phone-tcp-port",
        type=int,
        default=38307,
        help="Lab fake-phone TCP port (0 disables). Real RFCOMM still accepted.",
    )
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
    log("tcp_listen", host=args.tcp_host, port=args.tcp_port, phone_tcp_port=args.phone_tcp_port)

    while not stop.is_set():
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

        try:
            conn, kind = accept_phone_peer(
                adapter=adapter,
                channel=args.channel,
                phone_tcp_host=args.tcp_host,
                phone_tcp_port=args.phone_tcp_port,
                client=client,
                stop=stop,
            )
            if conn is not None:
                log("piping", kind=kind)
                pipe_sockets(conn, client)
                try:
                    conn.close()
                except OSError:
                    pass
        except OSError as exc:
            log("session_error", error=str(exc))
            time.sleep(1.0)
        finally:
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
