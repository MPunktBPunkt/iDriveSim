#!/usr/bin/env python3
"""Synthetic BCL phone peer for iDriveSim.

Modes:
  --mode tcp     Connect to host phone-TCP port (default 38307) — reliable smoke
  --mode rfcomm  Connect RFCOMM from local adapter to HU adapter/channel

Profiles:
  --profile hs     INIT + peer HANDSHAKE only (default)
  --profile etch   HS + SP4 + OPEN 5001/WD + OPEN 4004 + sas_certificate/login/caps

Examples:
  python3 bt_host_fake_phone.py --mode tcp --port 38307
  python3 bt_host_fake_phone.py --mode tcp --profile etch --port 38307
  python3 bt_host_fake_phone.py --mode rfcomm --from C8:C9:A3:CB:7B:0A --to C8:C9:A3:CB:37:96 --channel 6
"""

from __future__ import annotations

import argparse
import json
import socket
import struct
import time

INIT = bytes.fromhex("12345678")
CMD_OPEN, CMD_DATA, CMD_HANDSHAKE, CMD_SELECTPROTO, CMD_DATAACK = 1, 2, 4, 5, 6
DEST_ETCH, DEST_WD = 4004, 5001
WD_PING = bytes.fromhex("13371337")

# Apache Etch sdbm hashes (seed 5381) — BMWRemoting
H_SAS_CERT = 0x304BA8BB
H_SAS_LOGIN = 0x7E002A4D
H_RHMI_CAPS = 0x06688121
H_MSG_ID = 0x6306B468
H_HANDLE = 0xA29699ED
H_PROP_NAME = 0x0E3999E5
H_CDS_GET = 0xBAA6A200
H_RESULT_SAS_CERT = 0x9C6372B8
H_RESULT_SAS_LOGIN = 0xA6B0FFCA
H_RESULT_CAPS = 0x19481364
H_RESULT_CDS_GET = 0xCD863443
H_CDS_EVENT = 0xAE0D3D69


def log(event: str, **fields) -> None:
    print(json.dumps({"ts": time.time(), "event": event, **fields}, separators=(",", ":")), flush=True)


def bcl(cmd: int, src: int, dest: int, payload: bytes = b"") -> bytes:
    return struct.pack(">HHHH", cmd, src, dest, len(payload)) + payload


def encode_handshake(version: int = 5, instance_id: int = 1, buffer_size: int = 0x4000) -> bytes:
    return bcl(CMD_HANDSHAKE, 0, 0, struct.pack(">HHI", version, instance_id, buffer_size))


def etch_wrap(body: bytes) -> bytes:
    return b"\xde\xad\xbe\xef" + struct.pack(">I", len(body)) + body


def etch_minimal_request(type_hash: int, msg_id: int) -> bytes:
    # 03 86 <type> 01 86 <_messageId> 87 <i64> 81
    body = (
        b"\x03\x86"
        + struct.pack(">I", type_hash)
        + b"\x01\x86"
        + struct.pack(">I", H_MSG_ID)
        + b"\x87"
        + struct.pack(">q", msg_id)
        + b"\x81"
    )
    return etch_wrap(body)


def etch_encode_string(s: str) -> bytes:
    b = s.encode("utf-8")
    if len(b) <= 31:
        return bytes([0x93, len(b)]) + b
    return bytes([0x93, 0x86]) + struct.pack(">I", len(b)) + b


def etch_cds_get_property(property_name: str, handle: int, msg_id: int) -> bytes:
    pname = etch_encode_string(property_name)
    body = (
        b"\x03\x86"
        + struct.pack(">I", H_CDS_GET)
        + b"\x03"  # 3 fields
        + b"\x86"
        + struct.pack(">I", H_MSG_ID)
        + b"\x87"
        + struct.pack(">q", msg_id)
        + b"\x86"
        + struct.pack(">I", H_HANDLE)
        + (bytes([handle]) if 0 <= handle <= 31 else b"\x86" + struct.pack(">i", handle))
        + b"\x86"
        + struct.pack(">I", H_PROP_NAME)
        + pname
        + b"\x81"
    )
    return etch_wrap(body)


def recv_until(sock: socket.socket, want: int, deadline: float) -> bytes:
    buf = b""
    while time.time() < deadline and len(buf) < want:
        try:
            chunk = sock.recv(max(64, want - len(buf)))
        except socket.timeout:
            break
        if not chunk:
            break
        buf += chunk
    return buf


def drain(sock: socket.socket, seconds: float = 0.8) -> bytes:
    sock.settimeout(0.2)
    end = time.time() + seconds
    buf = b""
    while time.time() < end:
        try:
            chunk = sock.recv(4096)
        except socket.timeout:
            continue
        if not chunk:
            break
        buf += chunk
    return buf


def parse_frames(buf: bytes) -> list[tuple[int, int, int, bytes]]:
    out: list[tuple[int, int, int, bytes]] = []
    i = 0
    while i + 8 <= len(buf):
        # skip INIT magic if present
        if buf[i : i + 4] == INIT:
            i += 4
            continue
        cmd, src, dest, ln = struct.unpack_from(">HHHH", buf, i)
        if i + 8 + ln > len(buf):
            break
        out.append((cmd, src, dest, buf[i + 8 : i + 8 + ln]))
        i += 8 + ln
    return out


def etch_type_hash(payload: bytes) -> int | None:
    if len(payload) < 14 or payload[:4] != b"\xde\xad\xbe\xef":
        return None
    body = payload[8:]
    if len(body) >= 6 and body[0] == 0x03 and body[1] == 0x86:
        return struct.unpack_from(">I", body, 2)[0]
    return None


def exchange_hs(sock: socket.socket, timeout: float) -> int:
    sock.settimeout(timeout)
    sock.sendall(INIT)
    log("sent_init")

    buf = recv_until(sock, 16, time.time() + timeout)
    if buf:
        log("rx", n=len(buf), hex=buf.hex())
    if len(buf) < 8:
        log("no_handshake", got=buf.hex())
        return 4

    sock.sendall(encode_handshake())
    log("sent_phone_handshake")
    extra = drain(sock, 0.5)
    if extra:
        log("rx_extra", hex=extra.hex())
    log("done", ok=True, profile="hs")
    return 0


def exchange_etch(sock: socket.socket, timeout: float) -> int:
    sock.settimeout(timeout)
    sock.sendall(INIT)
    log("sent_init")

    buf = recv_until(sock, 16, time.time() + min(timeout, 10))
    if buf:
        log("rx", n=len(buf), hex=buf[:64].hex())
    frames = parse_frames(buf)
    if not any(c == CMD_HANDSHAKE for c, *_ in frames) and len(buf) < 8:
        log("no_handshake", got=buf.hex())
        return 4

    sock.sendall(encode_handshake())
    log("sent_phone_handshake")

    # SP4 + OPEN WD + OPEN Etch (src=10 like field)
    src = 10
    sock.sendall(bcl(CMD_SELECTPROTO, src, 0, struct.pack(">H", 4)))
    log("sent_selectproto", proto=4)
    sock.sendall(bcl(CMD_OPEN, src, DEST_WD))
    log("sent_open_wd")
    sock.sendall(bcl(CMD_DATA, src, DEST_WD, WD_PING))
    log("sent_wd_ping")
    sock.sendall(bcl(CMD_OPEN, src, DEST_ETCH))
    log("sent_open_etch")

    mid = drain(sock, 1.0)
    if mid:
        log("rx_mid", n=len(mid), cmds=[c for c, *_ in parse_frames(mid)])

    # SAS certificate → expect challenge reply type 0x9c6372b8
    cert = etch_minimal_request(H_SAS_CERT, msg_id=1)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, cert))
    log("sent_sas_certificate", etch_len=len(cert))
    after_cert = drain(sock, 1.5)
    hashes = [etch_type_hash(p) for c, s, d, p in parse_frames(after_cert) if c == CMD_DATA and d == DEST_ETCH]
    log("rx_after_cert", n=len(after_cert), etch_hashes=[f"0x{h:08x}" for h in hashes if h is not None])
    if H_RESULT_SAS_CERT not in (hashes or []):
        log("missing_challenge", ok=False)
        return 5

    login = etch_minimal_request(H_SAS_LOGIN, msg_id=2)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, login))
    log("sent_sas_login", etch_len=len(login))
    after_login = drain(sock, 1.5)
    hashes = [etch_type_hash(p) for c, s, d, p in parse_frames(after_login) if c == CMD_DATA and d == DEST_ETCH]
    log("rx_after_login", n=len(after_login), etch_hashes=[f"0x{h:08x}" for h in hashes if h is not None])
    if H_RESULT_SAS_LOGIN not in (hashes or []):
        log("missing_login_ok", ok=False)
        return 6

    caps = etch_minimal_request(H_RHMI_CAPS, msg_id=3)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, caps))
    log("sent_rhmi_getCapabilities", etch_len=len(caps))
    after_caps = drain(sock, 1.5)
    hashes = [etch_type_hash(p) for c, s, d, p in parse_frames(after_caps) if c == CMD_DATA and d == DEST_ETCH]
    log("rx_after_caps", n=len(after_caps), etch_hashes=[f"0x{h:08x}" for h in hashes if h is not None])
    if H_RESULT_CAPS not in (hashes or []):
        log("missing_caps", ok=False)
        return 7

    cds = etch_cds_get_property("vehicle.VIN", handle=10, msg_id=4)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, cds))
    log("sent_cds_getPropertyAsync", property="vehicle.VIN")
    after_cds = drain(sock, 1.5)
    hashes = [etch_type_hash(p) for c, s, d, p in parse_frames(after_cds) if c == CMD_DATA and d == DEST_ETCH]
    log("rx_after_cds", n=len(after_cds), etch_hashes=[f"0x{h:08x}" for h in hashes if h is not None])
    if H_RESULT_CDS_GET not in (hashes or []) or H_CDS_EVENT not in (hashes or []):
        log("missing_cds_vin", ok=False, hashes=[f"0x{h:08x}" for h in hashes if h is not None])
        return 8

    # Confirm WD echo still works after Etch
    sock.sendall(bcl(CMD_DATA, src, DEST_WD, WD_PING))
    after_wd = drain(sock, 1.0)
    wd_echo = any(c == CMD_DATA and d == src and s == DEST_WD for c, s, d, p in parse_frames(after_wd))
    log("wd_echo_after_etch", ok=wd_echo, n=len(after_wd))

    log("done", ok=True, profile="etch")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", choices=("tcp", "rfcomm"), default="tcp")
    ap.add_argument("--profile", choices=("hs", "etch"), default="hs")
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=38307)
    ap.add_argument("--from", dest="src", default="")
    ap.add_argument("--to", dest="dst", default="")
    ap.add_argument("--channel", type=int, default=6)
    ap.add_argument("--timeout", type=float, default=15.0)
    args = ap.parse_args()

    exchange = exchange_etch if args.profile == "etch" else exchange_hs

    if args.mode == "tcp":
        s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        s.settimeout(args.timeout)
        log("connecting_tcp", host=args.host, port=args.port, profile=args.profile)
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
    log("connecting_rfcomm", src=src, dst=dst, channel=args.channel, profile=args.profile)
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
