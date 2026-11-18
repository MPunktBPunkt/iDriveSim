#!/usr/bin/env python3
"""Synthetic BCL phone peer for iDriveSim.

Modes:
  --mode tcp     Connect to host phone-TCP port (default 38307) — reliable smoke
  --mode rfcomm  Connect RFCOMM from local adapter to HU adapter/channel

Examples:
  python3 bt_host_fake_phone.py --mode tcp --port 38307
  python3 bt_host_fake_phone.py --mode rfcomm --from C8:C9:A3:CB:7B:0A --to C8:C9:A3:CB:37:96 --channel 6
"""

from __future__ import annotations

import argparse
import json
import socket
import struct
import time

INIT = bytes.fromhex("12345678")
CMD_HANDSHAKE = 4


def log(event: str, **fields) -> None:
    print(json.dumps({"ts": time.time(), "event": event, **fields}, separators=(",", ":")), flush=True)


def encode_handshake(version: int = 5, instance_id: int = 1, buffer_size: int = 0x4000) -> bytes:
    payload = struct.pack(">HHI", version, instance_id, buffer_size)
    return struct.pack(">HHHH", CMD_HANDSHAKE, 0, 0, len(payload)) + payload


def exchange(sock: socket.socket, timeout: float) -> int:
    sock.settimeout(timeout)
    sock.sendall(INIT)
    log("sent_init")

    buf = b""
    deadline = time.time() + timeout
    while time.time() < deadline and len(buf) < 16:
        try:
            chunk = sock.recv(64)
        except socket.timeout:
            break
        if not chunk:
            break
        buf += chunk
        log("rx", n=len(chunk), hex=chunk.hex())

    if len(buf) < 8:
        log("no_handshake", got=buf.hex())
        return 4

    sock.sendall(encode_handshake())
    log("sent_phone_handshake")
    sock.settimeout(2.0)
    try:
        extra = sock.recv(64)
        if extra:
            log("rx_extra", hex=extra.hex())
    except socket.timeout:
        pass
    log("done", ok=True)
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", choices=("tcp", "rfcomm"), default="tcp")
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=38307)
    ap.add_argument("--from", dest="src", default="")
    ap.add_argument("--to", dest="dst", default="")
    ap.add_argument("--channel", type=int, default=6)
    ap.add_argument("--timeout", type=float, default=15.0)
    args = ap.parse_args()

    if args.mode == "tcp":
        s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        s.settimeout(args.timeout)
        log("connecting_tcp", host=args.host, port=args.port)
        try:
            s.connect((args.host, args.port))
        except OSError as exc:
            log("connect_failed", error=str(exc))
            return 3
        log("connected_tcp")
        try:
            return exchange(s, args.timeout)
        finally:
            s.close()

    src = (args.src or "").upper()
    dst = (args.dst or "").upper()
    if not src or not dst:
        log("fatal", error="rfcomm mode requires --from and --to")
        return 2

    s = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
    try:
        s.bind((src, 0))
    except OSError as exc:
        log("bind_failed", error=str(exc), adapter=src)
        return 2

    s.settimeout(args.timeout)
    log("connecting_rfcomm", src=src, dst=dst, channel=args.channel)
    try:
        s.connect((dst, args.channel))
    except OSError as exc:
        log("connect_failed", error=str(exc))
        return 3
    log("connected_rfcomm", peer=str(s.getpeername()))
    try:
        return exchange(s, args.timeout)
    finally:
        s.close()


if __name__ == "__main__":
    raise SystemExit(main())
