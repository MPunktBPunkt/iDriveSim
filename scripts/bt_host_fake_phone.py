#!/usr/bin/env python3
"""Synthetic BCL phone peer for iDriveSim.

Modes:
  --mode tcp     Connect to host phone-TCP port (default 38307) — reliable smoke
  --mode rfcomm  Connect RFCOMM from local adapter to HU adapter/channel

Profiles:
  --profile hs      INIT + peer HANDSHAKE only (default)
  --profile etch    HS + SP4 + OPEN 5001/WD + OPEN 4004 + sas_certificate/login/caps
  --profile pidrive etch + am_create/am_registerApp(PiDrive) + Music NP setData 444–447

Flags:
  --sas-signed     etch: send PEM cert + PKCS#1 MD5 signature (Observe/Strict VALID path)

Examples:
  python3 bt_host_fake_phone.py --mode tcp --port 38307
  python3 bt_host_fake_phone.py --mode tcp --profile etch --port 38307
  python3 bt_host_fake_phone.py --mode tcp --profile etch --sas-signed --port 38307
  python3 bt_host_fake_phone.py --mode tcp --profile pidrive --port 38307 --hold 20
  python3 bt_host_fake_phone.py --mode rfcomm --from C8:C9:A3:CB:7B:0A --to C8:C9:A3:CB:37:96 --channel 6
"""

from __future__ import annotations

import argparse
import hashlib
import json
import socket
import struct
import time

INIT = bytes.fromhex("12345678")
CMD_OPEN, CMD_DATA, CMD_HANDSHAKE, CMD_SELECTPROTO, CMD_DATAACK = 1, 2, 4, 5, 6
DEST_ETCH, DEST_WD = 4004, 5001
WD_PING = bytes.fromhex("13371337")
APP_AUTH_PAD_U32 = 0x02000000

PIDRIVE_PACKAGE = "me.pidrive.app"
PIDRIVE_NAME = "PiDrive"
# Field Handle-23 Music spine (B3) — lab seed marks handle 23 as music.
MUSIC_HANDLE = 23
MUSIC_MODEL_SOURCE = 444
MUSIC_MODEL_ARTIST = 445
MUSIC_MODEL_ALBUM = 446
MUSIC_MODEL_TITLE = 447

# Apache Etch sdbm hashes (seed 5381) — BMWRemoting FQN for methods
H_SAS_CERT = 0x304BA8BB
H_SAS_LOGIN = 0x7E002A4D
H_RHMI_CAPS = 0x06688121
H_MSG_ID = 0x6306B468
H_DATA = 0x144A776F  # EtchSdbm.Hash("data") seed 5381
H_HANDLE = 0xA29699ED
H_PROP_NAME = 0x0E3999E5
H_CDS_GET = 0xBAA6A200  # cds_getPropertyAsync
H_RESULT_SAS_CERT = 0x9C6372B8
H_RESULT_SAS_LOGIN = 0xA6B0FFCA
H_RESULT_CAPS = 0x19481364
H_RESULT_CDS_GET = 0xCD863443
H_CDS_EVENT = 0xAE0D3D69
H_AM_CREATE = 0xABB8BE4D
H_RESULT_AM_CREATE = 0xD46993CA
H_AM_REGISTER = 0x714679AD
H_RESULT_AM_REGISTER = 0xE52B6070
H_RHMI_SET_DATA = 0x5485CD21
H_RESULT_RHMI_SET_DATA = 0x9358A564
H_RESULT_FIELD = 0x8104FDC2  # etch_hash("result")
H_MODEL_ID = 0x896FEF7F
H_VALUE = 0x38849BAC
H_ID = 0x5A24FCC0
H_NAME = 0xE5879D30
H_CATEGORY = 0x39E94503
H_APP_ID = 0x61D33EF7
H_APP_NAME = 0x914A33E7


def log(event: str, **fields) -> None:
    print(json.dumps({"ts": time.time(), "event": event, **fields}, separators=(",", ":")), flush=True)


def bcl(cmd: int, src: int, dest: int, payload: bytes = b"") -> bytes:
    return struct.pack(">HHHH", cmd, src, dest, len(payload)) + payload


def encode_handshake(version: int = 5, instance_id: int = 1, buffer_size: int = 0x4000) -> bytes:
    return bcl(CMD_HANDSHAKE, 0, 0, struct.pack(">HHI", version, instance_id, buffer_size))


def etch_wrap(body: bytes) -> bytes:
    return b"\xde\xad\xbe\xef" + struct.pack(">I", len(body)) + body


def etch_encode_int(n: int, force_i64: bool = False) -> bytes:
    # Match iDriveSim.Bcl.Etch.EtchCodec.EncodeIntValue tags.
    if force_i64 or n < -0x80000000 or n > 0x7FFFFFFF:
        return b"\x87" + struct.pack(">q", n)  # TcLong
    if 0 <= n <= 31:
        return bytes([n])
    if -32 <= n <= -1:
        return bytes([n & 0xFF])
    if -0x80 <= n <= 0x7F:
        return b"\x84" + struct.pack(">b", n)  # TcByte
    if -0x8000 <= n <= 0x7FFF:
        return b"\x85" + struct.pack(">h", n)  # TcShort
    return b"\x86" + struct.pack(">i", n)  # TcInt


def etch_encode_bytes(data: bytes) -> bytes:
    return b"\x8b" + etch_encode_int(len(data)) + data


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


def etch_request_with_data(type_hash: int, data: bytes, msg_id: int) -> bytes:
    body = (
        b"\x03\x86"
        + struct.pack(">I", type_hash)
        + etch_encode_int(2)
        + b"\x86"
        + struct.pack(">I", H_MSG_ID)
        + b"\x87"
        + struct.pack(">q", msg_id)
        + b"\x86"
        + struct.pack(">I", H_DATA)
        + etch_encode_bytes(data)
        + b"\x81"
    )
    return etch_wrap(body)


def extract_sas_challenge(buf: bytes) -> bytes | None:
    """Find 16-B challenge in _result_sas_certificate (TcBytes len=16 → 8b 10 <chal>)."""
    for _cmd, _s, _d, payload in parse_frames(buf):
        if etch_type_hash(payload) != H_RESULT_SAS_CERT:
            continue
        if len(payload) < 14 or payload[:4] != b"\xde\xad\xbe\xef":
            continue
        body = payload[8:]
        idx = body.find(b"\x8b\x10")
        if idx >= 0 and idx + 2 + 16 <= len(body):
            return body[idx + 2 : idx + 18]
    return None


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


def etch_field(field_hash: int, value: bytes) -> bytes:
    return b"\x86" + struct.pack(">I", field_hash) + value


def etch_encode_handle(handle: int) -> bytes:
    if 0 <= handle <= 31:
        return bytes([handle])
    return etch_encode_int(handle)


def etch_top_struct(type_hash: int, fields: list[tuple[int, bytes]], msg_id: int | None = None) -> bytes:
    parts: list[bytes] = []
    n = len(fields) + (1 if msg_id is not None else 0)
    if msg_id is not None:
        parts.append(etch_field(H_MSG_ID, b"\x87" + struct.pack(">q", msg_id)))
    for fh, val in fields:
        parts.append(etch_field(fh, val))
    body = b"\x03\x86" + struct.pack(">I", type_hash) + etch_encode_int(n) + b"".join(parts) + b"\x81"
    return etch_wrap(body)


def etch_am_create(msg_id: int) -> bytes:
    return etch_top_struct(H_AM_CREATE, [], msg_id=msg_id)


def etch_am_register_pidrive(am_handle: int, msg_id: int) -> bytes:
    return etch_top_struct(
        H_AM_REGISTER,
        [
            (H_HANDLE, etch_encode_handle(am_handle)),
            (H_ID, etch_encode_string(PIDRIVE_PACKAGE)),
            (H_NAME, etch_encode_string(PIDRIVE_NAME)),
            (H_CATEGORY, etch_encode_string("Multimedia")),
            (H_APP_ID, etch_encode_string(PIDRIVE_PACKAGE)),
            (H_APP_NAME, etch_encode_string(PIDRIVE_NAME)),
        ],
        msg_id=msg_id,
    )


def etch_rhmi_set_data(handle: int, model_id: int, value: str, msg_id: int) -> bytes:
    return etch_top_struct(
        H_RHMI_SET_DATA,
        [
            (H_HANDLE, etch_encode_handle(handle)),
            (H_MODEL_ID, etch_encode_int(model_id)),
            (H_VALUE, etch_encode_string(value)),
        ],
        msg_id=msg_id,
    )


def extract_create_handle(buf: bytes, result_hash: int) -> int | None:
    """Parse int result from *_create reply (field hash 'result')."""
    for _cmd, _s, _d, payload in parse_frames(buf):
        if etch_type_hash(payload) != result_hash:
            continue
        if len(payload) < 14 or payload[:4] != b"\xde\xad\xbe\xef":
            continue
        body = payload[8:]
        needle = b"\x86" + struct.pack(">I", H_RESULT_FIELD)
        idx = body.find(needle)
        if idx < 0:
            continue
        pos = idx + 5
        if pos >= len(body):
            continue
        tag = body[pos]
        if tag <= 31:
            return tag
        if tag == 0x84 and pos + 1 < len(body):
            return struct.unpack_from(">b", body, pos + 1)[0]
        if tag == 0x85 and pos + 2 < len(body):
            return struct.unpack_from(">h", body, pos + 1)[0]
        if tag == 0x86 and pos + 4 < len(body):
            return struct.unpack_from(">i", body, pos + 1)[0]
    return None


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


def exchange_etch(
    sock: socket.socket,
    timeout: float,
    sas_signed: bool = False,
    *,
    pidrive: bool = False,
    hold: float = 0.0,
) -> int:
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
    # First request may be empty (AcceptAny) or PEM (signed path); signed path
    # re-sends cert after challenge is known is wrong — cert first, then sign login.
    # For signed: send a placeholder cert first to get challenge, then we need
    # challenge before login. Cert PEM can be generated before challenge; only
    # the login signature depends on challenge.
    pem: bytes | None = None
    if sas_signed:
        # Generate key/cert up front; signature after challenge.
        from cryptography.hazmat.primitives.asymmetric import rsa
        from cryptography import x509
        from cryptography.hazmat.primitives import hashes, serialization
        from cryptography.x509.oid import NameOID
        import datetime as dt

        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        subj = x509.Name(
            [x509.NameAttribute(NameOID.COMMON_NAME, "a4a_app_BMWTouchCommand_Connection_00.00.10")]
        )
        now = dt.datetime.now(dt.timezone.utc)
        cert_obj = (
            x509.CertificateBuilder()
            .subject_name(subj)
            .issuer_name(subj)
            .public_key(key.public_key())
            .serial_number(1)
            .not_valid_before(now - dt.timedelta(days=1))
            .not_valid_after(now + dt.timedelta(days=365))
            .sign(key, hashes.SHA256())
        )
        pem = cert_obj.public_bytes(serialization.Encoding.PEM)
        cert = etch_request_with_data(H_SAS_CERT, pem, msg_id=1)
    else:
        cert = etch_minimal_request(H_SAS_CERT, msg_id=1)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, cert))
    log("sent_sas_certificate", etch_len=len(cert), signed=sas_signed)
    after_cert = drain(sock, 1.5)
    hashes = [etch_type_hash(p) for c, s, d, p in parse_frames(after_cert) if c == CMD_DATA and d == DEST_ETCH]
    log("rx_after_cert", n=len(after_cert), etch_hashes=[f"0x{h:08x}" for h in hashes if h is not None])
    if H_RESULT_SAS_CERT not in (hashes or []):
        log("missing_challenge", ok=False)
        return 5

    if sas_signed:
        chal = extract_sas_challenge(after_cert)
        if chal is None:
            log("challenge_parse_failed", ok=False, hex=after_cert[:80].hex())
            return 5
        pad = hashlib.md5(struct.pack(">I", APP_AUTH_PAD_U32)).digest()
        xored = bytes(a ^ b for a, b in zip(chal, pad))
        digest = hashlib.md5(xored).digest()
        from cryptography.hazmat.primitives.asymmetric import padding as asym_padding
        from cryptography.hazmat.primitives import hashes as chashes
        from cryptography.hazmat.primitives.asymmetric.utils import Prehashed

        # C# SasVerify uses RSA.VerifyHash(digest16, MD5, PKCS1) — sign prehashed digest.
        sig = key.sign(digest, asym_padding.PKCS1v15(), Prehashed(chashes.MD5()))
        log("signed_login", chal=chal.hex(), digest=digest.hex(), sig_len=len(sig))
        login = etch_request_with_data(H_SAS_LOGIN, sig, msg_id=2)
    else:
        login = etch_minimal_request(H_SAS_LOGIN, msg_id=2)
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, login))
    log("sent_sas_login", etch_len=len(login), signed=sas_signed)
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

    if not pidrive:
        log("done", ok=True, profile="etch")
        return 0

    # --- PiDrive AM + Music NP spine (lab first product step) ---
    msg_id = 5
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, etch_am_create(msg_id)))
    log("sent_am_create", msg_id=msg_id)
    after_am = drain(sock, 1.5)
    am_hashes = [
        etch_type_hash(p) for c, s, d, p in parse_frames(after_am) if c == CMD_DATA and d == DEST_ETCH
    ]
    log(
        "rx_after_am_create",
        n=len(after_am),
        etch_hashes=[f"0x{h:08x}" for h in am_hashes if h is not None],
    )
    am_handle = extract_create_handle(after_am, H_RESULT_AM_CREATE) or 10
    log("am_handle", handle=am_handle)

    msg_id += 1
    sock.sendall(bcl(CMD_DATA, src, DEST_ETCH, etch_am_register_pidrive(am_handle, msg_id)))
    log(
        "sent_am_registerApp",
        name=PIDRIVE_NAME,
        package=PIDRIVE_PACKAGE,
        category="Multimedia",
        handle=am_handle,
    )
    after_reg = drain(sock, 1.5)
    reg_hashes = [
        etch_type_hash(p) for c, s, d, p in parse_frames(after_reg) if c == CMD_DATA and d == DEST_ETCH
    ]
    log(
        "rx_after_am_registerApp",
        n=len(after_reg),
        etch_hashes=[f"0x{h:08x}" for h in reg_hashes if h is not None],
        void_ok=H_RESULT_AM_REGISTER in (reg_hashes or []),
    )
    if H_RESULT_AM_REGISTER not in (reg_hashes or []):
        log("missing_am_register_void", ok=False)
        return 9

    # Music NP spine on Field handle 23 (seeded as …music in BehavioralSim)
    spine = (
        (MUSIC_MODEL_SOURCE, PIDRIVE_NAME),
        (MUSIC_MODEL_ARTIST, "PiDrive Menu"),
        (MUSIC_MODEL_ALBUM, "Lab Test"),
        (MUSIC_MODEL_TITLE, "RHMI Field Probe"),
    )
    for model_id, value in spine:
        msg_id += 1
        sock.sendall(
            bcl(CMD_DATA, src, DEST_ETCH, etch_rhmi_set_data(MUSIC_HANDLE, model_id, value, msg_id))
        )
        log("sent_rhmi_setData", handle=MUSIC_HANDLE, modelId=model_id, value=value)
        after_sd = drain(sock, 0.8)
        sd_hashes = [
            etch_type_hash(p)
            for c, s, d, p in parse_frames(after_sd)
            if c == CMD_DATA and d == DEST_ETCH
        ]
        log(
            "rx_after_setData",
            modelId=model_id,
            void_ok=H_RESULT_RHMI_SET_DATA in (sd_hashes or []),
            etch_hashes=[f"0x{h:08x}" for h in sd_hashes if h is not None],
        )

    # Hold pipe so Web projection / UI can observe Active + am_reg
    hold_s = max(0.0, float(hold))
    if hold_s > 0:
        log("holding", seconds=hold_s)
        end = time.time() + hold_s
        while time.time() < end:
            sock.sendall(bcl(CMD_DATA, src, DEST_WD, WD_PING))
            drain(sock, min(1.0, max(0.2, end - time.time())))
            time.sleep(min(2.0, max(0.0, end - time.time())))

    log("done", ok=True, profile="pidrive", am_handle=am_handle, hold=hold_s)
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", choices=("tcp", "rfcomm"), default="tcp")
    ap.add_argument("--profile", choices=("hs", "etch", "pidrive"), default="hs")
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=38307)
    ap.add_argument("--from", dest="src", default="")
    ap.add_argument("--to", dest="dst", default="")
    ap.add_argument("--channel", type=int, default=6)
    ap.add_argument("--timeout", type=float, default=15.0)
    ap.add_argument(
        "--hold",
        type=float,
        default=15.0,
        help="pidrive: seconds to keep BCL Active after register/setData (default 15)",
    )
    ap.add_argument(
        "--sas-signed",
        action="store_true",
        help="etch: PEM cert + PKCS#1 MD5 login signature (VALID Observe/Strict)",
    )
    args = ap.parse_args()

    def run_exchange(sock: socket.socket) -> int:
        if args.profile in ("etch", "pidrive"):
            # pidrive needs headroom for AM/RHMI + hold
            timeout = args.timeout if args.profile == "etch" else max(args.timeout, args.hold + 25.0)
            return exchange_etch(
                sock,
                timeout,
                sas_signed=args.sas_signed,
                pidrive=args.profile == "pidrive",
                hold=args.hold if args.profile == "pidrive" else 0.0,
            )
        return exchange_hs(sock, args.timeout)

    if args.mode == "tcp":
        s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        s.settimeout(args.timeout)
        log(
            "connecting_tcp",
            host=args.host,
            port=args.port,
            profile=args.profile,
            sas_signed=args.sas_signed,
        )
        try:
            s.connect((args.host, args.port))
        except OSError as exc:
            log("connect_failed", error=str(exc))
            return 3
        log("connected_tcp")
        try:
            return run_exchange(s)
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
    log(
        "connecting_rfcomm",
        src=src,
        dst=dst,
        channel=args.channel,
        profile=args.profile,
        sas_signed=args.sas_signed,
    )
    try:
        s.connect((dst, args.channel))
    except OSError as exc:
        log("connect_failed", error=str(exc))
        return 3
    log("connected_rfcomm", peer=str(s.getpeername()))
    try:
        return run_exchange(s)
    finally:
        s.close()


if __name__ == "__main__":
    raise SystemExit(main())
