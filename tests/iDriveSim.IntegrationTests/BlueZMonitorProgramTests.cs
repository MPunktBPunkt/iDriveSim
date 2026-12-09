using System.Diagnostics;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class BlueZMonitorProgramTests
{
    [Fact]
    public async Task Actual_host_program_filters_mixed_kernel_datagrams_and_checks_sysfs_ownership_offline()
    {
        // Run the unchanged host functions on a fake directory tree and synthetic
        // datagrams. Guard against accidental real sockets; do not enter __main__.
        // This fixture needs a local Python 3 interpreter, but neither Linux nor BlueZ.
        var fixture = """
import os, sys, types, socket
from unittest.mock import patch, mock_open, MagicMock
from contextlib import ExitStack
sys.modules['fcntl'] = types.SimpleNamespace(LOCK_EX=2, LOCK_NB=4, flock=None, ioctl=None)
def forbidden(*args, **kwargs):
    raise AssertionError('No socket or hardware allowed in this test')
socket.socket = forbidden
socket.MSG_TRUNC = 32
socket.MSG_CTRUNC = 8
socket.SO_RXQ_OVFL = 40
socket.SO_MEMINFO = 55
__name__ = 'offline_fixture'
""" + "\n" + BlueZMonitorProgram.Source + "\n" + """
address = 'CA:FE:00:00:00:17'
addr = bytes.fromhex(address.replace(':',''))
root = '/virtual'
info = MagicMock()
info.fileno.return_value = 55
def failed(code, fn):
    try:
        fn()
    except Failure as e:
        assert e.args == (code,), e.args
    else:
        raise AssertionError('Expected source failure %s' % code)

with ExitStack() as st:
    listing = st.enter_context(patch.object(os, 'listdir', return_value=['hci17', 'hci17:3', 'hciX', 'hci017', 'hci65535', 'hci65536']))
    opened = st.enter_context(patch('builtins.open', mock_open(read_data=address.lower()+'\n')))
    lookup = lambda: resolve(root, address, info)
    assert lookup() == (17, os.path.join(root, 'hci17'))
    assert all(c.args[0].endswith(os.path.join('hci17','address')) for c in opened.call_args_list)
    listing.return_value = ['hci1', 'hci17']
    failed(1, lookup)
    listing.return_value = []
    failed(1, lookup)
    failed(1, lambda: resolve(root, '00:00:00:00:00:00', info))
    listing.return_value = ['hci17']
    st.enter_context(patch('__main__.hci_socket', return_value=info))
    st.enter_context(patch.object(os, 'O_DIRECTORY', 0x10000, create=True))
    st.enter_context(patch.object(os, 'open', return_value=77))
    close_fd = st.enter_context(patch.object(os, 'close'))
    lock = st.enter_context(patch.object(fcntl, 'flock', side_effect=BlockingIOError()))
    failed(2, lambda: capture(root, address, forbidden))
    lock.assert_called_once_with(77, 6)
    close_fd.assert_called_once_with(77)
    lock.side_effect = OSError(errno.ENOLCK, 'no locking')
    failed(11, lambda: capture(root, address, forbidden))
    st.enter_context(patch.object(os, 'stat', return_value=None))
    st.enter_context(patch.object(os, 'fstat', return_value=None))
    same = st.enter_context(patch.object(os.path, 'samestat', return_value=False))
    lock.side_effect = None
    failed(4, lambda: capture(root, address, forbidden))
    same.return_value = True
    verify = lambda: check(root, address, 17, 77, info)
    verify()
    failed(4, lambda: check(root, address, 18, 77, info))

    # Typical mainline sysfs: hciN exists but address does not. No raw socket
    # is bound for the read-only ioctl; controller identity must remain live.
    opened.side_effect = FileNotFoundError()
    st.enter_context(patch.object(os, 'uname', return_value=types.SimpleNamespace(machine='aarch64'), create=True))
    foreign = b'\x11\x22\x33\x44\x55\x66'
    devices = {17: addr, 1: foreign}
    def device_info(fd, request, buf, mutate):
        assert (fd, request, len(buf), mutate) == (55, 0x800448d3, 92, True)
        i, = struct.unpack_from('=H', buf)
        struct.pack_into('=H8s6s', buf, 0, i, ('hci%d' % i).encode(), devices[i][::-1])
        return 0
    ioctl = st.enter_context(patch.object(fcntl, 'ioctl', side_effect=device_info))
    listing.return_value = ['hci1', 'hci17']
    assert lookup() == (17, os.path.join(root, 'hci17'))
    devices[1] = addr
    failed(1, lookup)                           # Ambiguous even via fallback
    devices[17] = foreign
    failed(4, verify)                           # Address now belongs to hci1
    devices[1], devices[17] = foreign, addr
    verify()
    same.return_value = False
    failed(4, verify)                           # Same address/index, new inode
    same.return_value = True
    ioctl.side_effect = lambda fd, req, buf, mutate: struct.pack_into('=H8s6s', buf, 0, 3, b'hci3', addr[::-1])
    failed(9, lookup)                           # Never accept a misindexed reply
    ioctl.side_effect = OSError(errno.ENODEV, 'gone')
    failed(9, lookup)
    failed(4, verify)

with ExitStack() as st:
    sock = MagicMock()
    sock.__enter__.return_value = sock
    sock.fileno.return_value = 81
    st.enter_context(patch('__main__.hci_socket', return_value=sock))
    st.enter_context(patch.object(socket, 'AF_BLUETOOTH', 31, create=True))
    libc = st.enter_context(patch.object(ctypes, 'CDLL')).return_value
    libc.bind.return_value = 0
    with monitor() as bound:
        assert bound is sock
        libc.bind.assert_called_once_with(81, struct.pack('=HHH', 31, 0xffff, 2), 6)
        sock.setblocking.assert_called_once_with(False)
    libc.bind.return_value = -1
    st.enter_context(patch.object(ctypes, 'get_errno', return_value=errno.EPERM))
    failed(10, lambda: monitor().__enter__())
    assert sock.__exit__.call_count == 2

class FakeMonitor:
    def __init__(self, packets):
        self.packets = list(packets)
    def getsockopt(self, level, option, n):
        assert (level, option, n) == (socket.SOL_SOCKET, 55, 36)
        return bytes(n)
    def recvmsg(self, n, anc):
        if not self.packets:
            raise BlockingIOError()
        row = self.packets.pop(0)
        assert len(row[0]) <= n, 'Insufficient receive buffer for monitor datagram'
        return row

def pkt(index, opcode, payload, ancillary=(), flags=0):
    return (struct.pack('<HHH', opcode, index, len(payload)) + payload, ancillary, flags, None)

def drive(rows):
    global emit, clock
    s = FakeMonitor(rows)
    out = []
    emit = out.append
    clock = lambda: 1700000000000000
    with patch.object(select, 'select', side_effect=lambda *a: ([s] if s.packets else [0], [], [])), \
         patch.object(os, 'read', return_value=b'Q'):
        run(s, address, 17, lambda: None)
    return out

new = pkt(17, 0, bytes([0, 3]) + addr[::-1] + b'hci17\0\0\0')
other = pkt(2, 4, b'not-our-adapter')
control = pkt(17, 17, b'not-HCI')
global_note = pkt(65535, 12, b'global')
ops = (2, 3, 4, 5, 6, 7, 18, 19)
out = drive([new, other, control, global_note] + [pkt(17, op, b'synthetic') for op in ops])
assert [item[0:1] for item in out] == [b'H'] + [b'R']*len(ops) + [b'S']
assert struct.unpack('>H6sQ8sII', out[0][1:]) == (17, addr, 1700000000000000, b'btsnoop\0', 1, 2001)
for op, rec in zip(ops, out[1:-1]):
    length, included, flags, drops, ts = struct.unpack_from('>IIIIQ', rec, 1)
    assert (length, included, flags >> 16, flags & 0xffff, drops) == (9,9,17,op,0)
    assert (ts - 0x00e03ab44a676000) + 946684800000000 == 1700000000000000  # BlueZ epoch
    assert rec[25:] == b'synthetic'
assert [i[:1] for i in drive([other, pkt(2, 1, b'')])] == [b'H', b'S']
failed(4, lambda: drive([new, new]))
failed(4, lambda: drive([pkt(17, 0, bytes(16))]))
failed(4, lambda: drive([pkt(17, 3, b'x')]))  # No positive NEW_INDEX replay
failed(4, lambda: drive([new, pkt(17, 10, bytes(8))]))
failed(4, lambda: drive([pkt(17, 1, b'')]))
failed(4, lambda: drive([pkt(17, 9, b'')]))
failed(6, lambda: drive([pkt(17, 3, b'ab', flags=socket.MSG_TRUNC)]))
failed(6, lambda: drive([(b'\x02\x00\x11\x00\x08\x00xx', [], 0, None)]))
# ACL and ISO continuation packets, including the maximum monitor record.
large = []
for opcode, length in ((4, 1491), (5, 65535), (18, 4096), (19, 4096)):
    body = (bytes(range(256)) * 256)[:length-4]
    hci = struct.pack('<HH', 0x1001, len(body)) + body
    large.append((opcode, hci))
out = drive([new] + [pkt(17, op, hci) for op, hci in large])
assert [item[:1] for item in out] == [b'H'] + [b'R'] * len(large) + [b'S']
for (op, hci), rec in zip(large, out[1:-1]):
    assert struct.unpack_from('>III', rec, 1) == (len(hci), len(hci), 17 << 16 | op)
    assert rec[25:] == hci
failed(7, lambda: drive([pkt(2, 3, b'x', [(socket.SOL_SOCKET,getattr(socket,'SO_RXQ_OVFL',40),struct.pack('=I',1))])]))
with patch.object(FakeMonitor, 'getsockopt', side_effect=[bytes(36), struct.pack('=9I', *([0]*8 + [3]))]):
    failed(7, lambda: drive([new]))            # Drop visible only at stop, no more packets
with patch.object(FakeMonitor, 'getsockopt', side_effect=OSError(errno.ENOPROTOOPT, 'old kernel')):
    assert [i[:1] for i in drive([new])] == [b'H', b'S']

# Deterministic idle host: validate ownership before each heartbeat, renew
# the client lease only for K, and never acknowledge a missing client.
def idle(control, count):
    global emit
    out, now = [], [0.]
    emit = out.append
    def wait(read, write, err, timeout):
        now[0] += 1
        return ([0], [], [])
    verify = MagicMock()
    with patch.object(time, 'monotonic', side_effect=lambda: now[0]), \
         patch.object(select, 'select', side_effect=wait), \
         patch.object(os, 'read', side_effect=control):
        if count is None:
            failed(5, lambda: run(FakeMonitor([]), address, 17, verify))
        else:
            run(FakeMonitor([]), address, 17, verify)
            assert [i[:1] for i in out] == [b'H'] + [b'B'] * count + [b'S']
            assert verify.call_count == count + 1
idle([b'K'] * 12 + [b'Q'], 12)
idle([b'?'] * 8, None)
""";
        var psi = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            ArgumentList = { "-I", "-B", "-u", "-c", fixture },
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        using var child = Process.Start(psi)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var errors = new char[4096];
            var read = await child.StandardError.ReadBlockAsync(errors.AsMemory(), deadline.Token);
            await child.WaitForExitAsync(deadline.Token);
            Assert.True(child.ExitCode == 0, new string(errors, 0, read));
        }
        finally
        {
            if (!child.HasExited) { child.Kill(true); await child.WaitForExitAsync(); }
        }
    }
}
