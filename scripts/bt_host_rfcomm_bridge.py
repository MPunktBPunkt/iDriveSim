#!/usr/bin/env python3
"""RFCOMM/TCP ↔ HU-TCP bridge for iDriveSim (BlueZ host).

Phone peer via:
  - BlueZ ProfileManager SPP (0x1101) NewConnection  [preferred for AAIDRIVE]
  - raw RFCOMM listen
  - lab phone-TCP port
"""

from __future__ import annotations

import argparse
import json
import os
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
    addrs = []
    for line in out.splitlines():
        parts = line.split()
        if len(parts) >= 2 and parts[0] == "Controller":
            addrs.append(parts[1].upper())
    return addrs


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


class SppProfileService:
    """Registers Serial Port profile and queues accepted RFCOMM FDs."""

    def __init__(self, channel: int, name: str = "BMW Serial Port"):
        self.channel = channel
        self.name = name
        self._queue: list[socket.socket] = []
        self._cond = threading.Condition()
        self._ok = False
        self._error: Optional[str] = None
        self._thread: Optional[threading.Thread] = None

    def start(self) -> None:
        self._thread = threading.Thread(target=self._run, name="spp-profile", daemon=True)
        self._thread.start()
        # wait briefly for registration
        deadline = time.time() + 5
        while time.time() < deadline and not self._ok and self._error is None:
            time.sleep(0.05)
        if self._error:
            raise RuntimeError(self._error)
        if not self._ok:
            raise RuntimeError("SPP profile registration timed out")

    def pop(self, timeout: float) -> Optional[socket.socket]:
        with self._cond:
            ok = self._cond.wait_for(lambda: bool(self._queue), timeout=timeout)
            if not ok:
                return None
            return self._queue.pop(0)

    def _run(self) -> None:
        try:
            import dbus
            import dbus.mainloop.glib
            import dbus.service
            from gi.repository import GLib
        except Exception as exc:  # noqa: BLE001
            self._error = f"dbus/gi missing: {exc}"
            return

        dbus.mainloop.glib.DBusGMainLoop(set_as_default=True)
        bus = dbus.SystemBus()
        path = "/org/idrivesim/spp_profile"

        parent = self

        class Profile(dbus.service.Object):
            def __init__(self):
                super().__init__(bus, path)

            @dbus.service.method("org.bluez.Profile1", in_signature="", out_signature="")
            def Release(self):
                log("spp_release")

            @dbus.service.method("org.bluez.Profile1", in_signature="oha{sv}", out_signature="")
            def NewConnection(self, device, fd, properties):
                try:
                    sock = socket.fromfd(fd.take(), socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
                    sock.setblocking(True)
                except Exception as exc:  # noqa: BLE001
                    log("spp_newconn_fd_error", error=str(exc), device=str(device))
                    return
                log("spp_newconn", device=str(device), props={str(k): str(v) for k, v in dict(properties).items()})
                with parent._cond:
                    parent._queue.append(sock)
                    parent._cond.notify_all()

            @dbus.service.method("org.bluez.Profile1", in_signature="o", out_signature="")
            def RequestDisconnection(self, device):
                log("spp_disconnect_req", device=str(device))

        try:
            bus.request_name("org.idrivesim.SppProfile")
        except Exception as exc:  # noqa: BLE001
            log("spp_name_warn", error=str(exc))

        pm = dbus.Interface(bus.get_object("org.bluez", "/org/bluez"), "org.bluez.ProfileManager1")
        try:
            pm.UnregisterProfile(path)
        except Exception:
            pass

        Profile()
        try:
            pm.RegisterProfile(
                path,
                SPP_UUID,
                {
                    "Name": self.name,
                    "Service": SPP_UUID,
                    "Role": "server",
                    "Channel": dbus.UInt16(self.channel),
                    "RequireAuthentication": False,
                    "RequireAuthorization": False,
                    "AutoConnect": False,
                },
            )
        except Exception as exc:  # noqa: BLE001
            self._error = f"RegisterProfile failed: {exc}"
            log("spp_register_failed", error=str(exc))
            return

        self._ok = True
        log("spp_registered", channel=self.channel, uuid=SPP_UUID, name=self.name)
        loop = GLib.MainLoop()
        loop.run()


def rfcomm_listeners(adapter: str, primary: int, fallback: bool):
    """The phone chooses the channel. Never switch an established connection."""
    channels = (6, 10) if primary == 6 and fallback else (primary,)
    for channel in channels:
        rf = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
        try:
            rf.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            rf.bind((adapter, channel))
            rf.listen(1)
            rf.settimeout(1.0)
        except OSError as exc:
            rf.close()
            log("rfcomm_listen_skip", channel=channel, error=str(exc), note="SPP profile may own channel")
            continue
        log("rfcomm_listen", adapter=adapter, channel=channel)
        yield rf, "rfcomm" if channel == primary else "rfcomm-10"


def accept_phone_peer(
    *,
    adapter: str,
    channel: int,
    phone_tcp_host: str,
    phone_tcp_port: int,
    client: socket.socket,
    stop: threading.Event,
    spp: Optional[SppProfileService],
    fallback: bool = False,
) -> tuple[Optional[socket.socket], Optional[str]]:
    listeners: list[socket.socket] = []
    kinds: dict[int, str] = {}

    for rf, kind in rfcomm_listeners(adapter, channel, fallback):
        listeners.append(rf)
        kinds[rf.fileno()] = kind

    phone_tcp = None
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

            if spp is not None:
                sock = spp.pop(timeout=0.2)
                if sock is not None:
                    return sock, "spp-profile"

            if not listeners:
                time.sleep(0.2)
                continue

            try:
                readable, _, _ = select.select(listeners, [], [], 0.5)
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
    ap.add_argument("--fallback-10", action="store_true", help="Also listen on RFCOMM 10 when primary is 6")
    ap.add_argument("--tcp-host", default="127.0.0.1")
    ap.add_argument("--tcp-port", type=int, default=38306)
    ap.add_argument("--phone-tcp-port", type=int, default=38307)
    ap.add_argument("--sdp", action="store_true", help="legacy flag; SPP profile is default")
    ap.add_argument("--no-spp-profile", action="store_true")
    ap.add_argument("--spp-name", default="Serial Port")
    args = ap.parse_args()

    adapter = (args.adapter or "").upper()
    if not adapter:
        ctrls = list_controllers()
        if not ctrls:
            log("fatal", error="no_controllers")
            return 2
        adapter = ctrls[0]
        log("adapter_selected", adapter=adapter, candidates=ctrls)

    stop = threading.Event()

    def _stop(*_a):
        log("stopping")
        stop.set()

    signal.signal(signal.SIGINT, _stop)
    signal.signal(signal.SIGTERM, _stop)

    spp = None
    if not args.no_spp_profile:
        try:
            spp = SppProfileService(args.channel, name=args.spp_name)
            spp.start()
        except Exception as exc:  # noqa: BLE001
            log("spp_disabled", error=str(exc))
            spp = None

    tcp_server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    tcp_server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    tcp_server.bind((args.tcp_host, args.tcp_port))
    tcp_server.listen(1)
    tcp_server.settimeout(1.0)
    log("tcp_listen", host=args.tcp_host, port=args.tcp_port, phone_tcp_port=args.phone_tcp_port, spp=bool(spp))

    while not stop.is_set():
        client = None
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

        # Keep HU TCP across RFCOMM flaps. Phone often sends a 56-B DEADBEEF knock,
        # closes RFCOMM, then re-opens SPP with real INIT. Closing TCP here forced
        # iDriveSim to re-arm and raced the phone → AAIdrive green↔grey flicker.
        try:
            flaps = 0
            while not stop.is_set() and tcp_client_alive(client):
                conn, kind = accept_phone_peer(
                    adapter=adapter,
                    channel=args.channel,
                    fallback=args.fallback_10,
                    phone_tcp_host=args.tcp_host,
                    phone_tcp_port=args.phone_tcp_port,
                    client=client,
                    stop=stop,
                    spp=spp,
                )
                if conn is None:
                    break
                log("piping", kind=kind, flap=flaps)
                pipe_sockets(conn, client)
                try:
                    conn.close()
                except OSError:
                    pass
                flaps += 1
                if not tcp_client_alive(client):
                    break
                log("rfcomm_flap_rearm", flap=flaps, note="same HU TCP — waiting for next SPP")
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
