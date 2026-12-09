namespace iDriveSim.Hosting.Capture;

// Executed in memory with python3 -I -B -u -c. Linux HCI_CHANNEL_MONITOR
// is passive and binds to HCI_DEV_NONE by design. Filter *before* stdout.
// stdout is binary; stdin is a heartbeat/stop pipe, never Bluetooth traffic.
internal static class BlueZMonitorProgram
{
    internal const string Source = """
import ctypes, errno, fcntl, os, re, select, socket, struct, sys, time
from contextlib import ExitStack, contextmanager

class Failure(Exception):
    pass

def emit(data):
    view = memoryview(data)
    deadline = time.monotonic() + 3
    while view:
        remain = deadline - time.monotonic()
        if remain <= 0 or not select.select([], [1], [], remain)[1]:
            raise BrokenPipeError()
        try:
            view = view[os.write(1, view):]
        except BlockingIOError:
            pass

def clock():
    return time.time_ns() // 1000

def hci_socket():
    return socket.socket(socket.AF_BLUETOOTH, socket.SOCK_RAW, socket.BTPROTO_HCI)

def socket_option(name, generic, sparc, parisc):
    if hasattr(socket, name):
        return getattr(socket, name)
    arch = os.uname().machine.lower()
    if arch.startswith(('sparc', 'sun4')):
        return sparc
    return parisc if arch.startswith('parisc') else generic

def kernel_address(info, index, name):
    # HCIGETDEVINFO = _IOR('H', 211, int). Linux varies the read-direction
    # bit by ABI. The pointed-to struct hci_dev_info is 92 bytes, not an int.
    arch = os.uname().machine.lower()
    alt = arch.startswith(('alpha', 'mips', 'parisc', 'ppc', 'powerpc', 'sparc', 'sun4'))
    request = (0x40000000 if alt else 0x80000000) | 0x000448d3
    buf = bytearray(92)
    struct.pack_into('=H', buf, 0, index)
    try:
        fcntl.ioctl(info.fileno(), request, buf, True)
    except OSError:
        raise Failure(9)
    dev, returned_name, bdaddr = struct.unpack_from('=H8s6s', buf)
    if dev != index or returned_name.rstrip(b'\0') != name.encode('ascii'):
        raise Failure(9)
    return ':'.join('%02X' % b for b in reversed(bdaddr))

def resolve(root, address, info):
    if address in ('00:00:00:00:00:00', 'FF:FF:FF:FF:FF:FF'):
        raise Failure(1)                      # Unspecified/broadcast, not an identity
    matches = []
    for name in os.listdir(root):
        if not re.fullmatch(r'hci(?:0|[1-9][0-9]{0,4})', name):
            continue
        index = int(name[3:])
        if index >= 0xffff:                   # Never truncate or use HCI_DEV_NONE
            continue
        path = os.path.join(root, name)
        try:
            with open(os.path.join(path, 'address'), encoding='ascii') as f:
                observed = f.read(32).strip().upper()
        except (FileNotFoundError, PermissionError):
            # Mainline hci_sysfs exposes the controller directory, not address.
            # An unbound socket reads kernel state; no bind, scan or HCI command.
            observed = kernel_address(info, index, name)
        if not re.fullmatch(r'(?:[0-9A-F]{2}:){5}[0-9A-F]{2}', observed):
            raise Failure(9)
        if observed == address:
            matches.append((index, path))
    if len(matches) != 1:
        raise Failure(1)
    return matches[0]

def check(root, address, index, fd, info):
    try:
        current, path = resolve(root, address, info)
        if current == index and os.path.samestat(os.fstat(fd), os.stat(path)):
            return
    except (OSError, Failure):
        pass
    raise Failure(4)

@contextmanager
def monitor():
    # Python's AF_BLUETOOTH address tuple does not expose hci_channel on all
    # supported Python versions. Only the passive channel is ever bound.
    with hci_socket() as s:
        addr = struct.pack('=HHH', socket.AF_BLUETOOTH, 0xffff, 2)
        libc = ctypes.CDLL(None, use_errno=True)
        if libc.bind(s.fileno(), addr, len(addr)) != 0:
            if ctypes.get_errno() in (errno.EACCES, errno.EPERM):
                raise Failure(10)
            raise OSError(ctypes.get_errno(), 'monitor bind')
        s.setblocking(False)
        try:
            s.setsockopt(socket.SOL_SOCKET, socket_option('SO_RXQ_OVFL', 40, 0x24, 0x4021), 1)
        except OSError:
            pass
        yield s

def capture(root, address, open_monitor):
    with ExitStack() as stack:
        info = stack.enter_context(hci_socket())
        index, path = resolve(root, address, info)
        fd = os.open(path, os.O_RDONLY | os.O_DIRECTORY)
        stack.callback(os.close, fd)
        # Kernel-released, cooperative per-controller lock; creates no file.
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise Failure(2)
        except OSError:
            raise Failure(11)
        def verify():
            check(root, address, index, fd, info)
        verify()
        with open_monitor() as s:
            verify()
            run(s, address, index, verify)

def run(s, address, index, verify):
    addr = bytes.fromhex(address.replace(':',''))
    overflow = socket_option('SO_RXQ_OVFL', 40, 0x24, 0x4021)
    meminfo = socket_option('SO_MEMINFO', 55, 0x39, 0x4030)
    def check_drops():
        # hci_sock_recvmsg need not supply overflow cmsgs. Linux independently
        # counts receive-queue drops in SO_MEMINFO[SK_MEMINFO_DROPS].
        try:
            stats = s.getsockopt(socket.SOL_SOCKET, meminfo, 36)
        except OSError:
            return                           # Older/restricted kernel: unknown
        if len(stats) >= 36 and struct.unpack_from('=I', stats, 32)[0]:
            raise Failure(7)
    check_drops()
    emit(b'H' + struct.pack('>H6sQ', index, addr, clock()) +
         struct.pack('>8sII', b'btsnoop\0', 1, 2001))
    tick = time.monotonic() + 1
    lease = time.monotonic() + 8
    seen_new = False
    def packet():
        nonlocal seen_new
        data, ancillary, flags, _ = s.recvmsg(65541, 256)
        stamp = clock()
        if flags & (socket.MSG_TRUNC | socket.MSG_CTRUNC) or len(data) < 6:
            raise Failure(6)
        for level, kind, value in ancillary:
            if level == socket.SOL_SOCKET and kind == overflow:
                if len(value) != 4 or struct.unpack('=I', value)[0]:
                    raise Failure(7)
        opcode, dev, size = struct.unpack_from('<HHH', data)
        if len(data) != 6 + size:
            raise Failure(6)
        if dev != index:
            return
        if opcode in (1, 9):                  # DEL_INDEX / CLOSE_INDEX
            raise Failure(4)
        if opcode == 0:                       # Initial NEW_INDEX vs. reuse
            if seen_new or size != 16 or data[8:14][::-1] != addr:
                raise Failure(4)
            seen_new = True
        if opcode == 10 and (size != 8 or data[6:12][::-1] != addr):
            raise Failure(4)                  # INDEX_INFO contradicts identity
        # Command/event, ACL/SCO/ISO TX/RX only. No management, global notes
        # or control traffic. No decoding or logging of any HCI payload.
        if opcode in (2, 3, 4, 5, 6, 7, 18, 19):
            if not seen_new:                  # No matching bind-time replay
                raise Failure(4)
            record = struct.pack('>IIIIQ', size, size, index << 16 | opcode,
                                 0, stamp + 0x00dcddb30f2f8000)
            emit(b'R' + record + data[6:])
    while True:
        now = time.monotonic()
        if now >= lease:
            raise Failure(5)
        if now >= tick:
            verify()
            check_drops()
            emit(b'B' + struct.pack('>Q', clock()))
            tick = now + 1
        ready = select.select([0, s], [], [], max(0, min(tick, lease) - now))[0]
        if 0 in ready:
            control = os.read(0, 64)
            if not control:
                return                         # Client lost; release lock/socket
            if b'Q' in control:
                # Flush queued datagrams, but do not claim a clean cutoff if
                # the queue never empties within the stop window.
                end = time.monotonic() + 0.3
                while True:
                    try:
                        packet()
                    except BlockingIOError:
                        break
                    if time.monotonic() >= end:
                        raise Failure(8)
                verify()
                check_drops()
                emit(b'S' + struct.pack('>Q', clock()))
                return
            if b'K' in control:
                lease = time.monotonic() + 8
        if s in ready:
            packet()

if __name__ == '__main__':
    os.set_blocking(1, False)
    try:
        capture('/sys/class/bluetooth', sys.argv[1], monitor)
    except BrokenPipeError:
        pass
    except Exception as e:
        # Never pass free-form OS, SSH, Bluetooth or Python output to events.
        emit(b'E' + bytes([e.args[0] if isinstance(e, Failure) else 3]))
""";
}
