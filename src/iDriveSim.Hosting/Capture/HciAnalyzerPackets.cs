using System.Buffers.Binary;

namespace iDriveSim.Hosting.Capture;

internal sealed class HciAnalyzerPackets
{
    private readonly Dictionary<(int Adapter, int Handle), HciProfileChannels> links = new();
    private readonly Dictionary<(int Adapter, int Handle, bool Rx), Fragment> fragments = new();
    // SSP completion identifies the peer, not the handle. Addresses are used only for matching.
    private readonly Dictionary<(int Adapter, int Handle), ulong> aclPeers = new();
    internal long Recognized { get; private set; }
    internal long Unknown { get; private set; }
    internal int Pending => fragments.Count;

    private sealed record Fragment(HciAnalyzerPacket First, byte[] Data, int Written);

    public void Clear()
    {
        Unknown += fragments.Count;
        links.Clear();
        fragments.Clear();
        aclPeers.Clear();
    }

    internal void Read(HciAnalyzerPacket p, uint link, uint flags, ReadOnlySpan<byte> b)
    {
        int op;
        if (link == 2001) op = (int)(flags & 0xffff);
        else if (link == 1001) op = (flags & 3) switch { 2 => 2, 3 => 3, 0 => 4, _ => 5 };
        else
        {
            if (b.Length == 0) { Unknown++; return; }
            op = b[0] switch { 1 => 2, 4 => 3, 2 => (flags & 1) == 0 ? 4 : 5, _ => -1 };
            b = b[1..];
        }

        switch (op)
        {
            case 2 when b.Length >= 3 && b.Length == b[2] + 3:
                // Deliberately never render command parameters, even for "benign" opcodes.
                p.Emit("HCI", "hci_command", $"opcode=0x{U16(b):x4}");
                break;
            case 3 when b.Length >= 2 && b.Length == b[1] + 2:
                Event(p, b);
                break;
            case 4 or 5 when b.Length >= 4 && b.Length == U16(b[2..]) + 4:
                Acl(p, op == 5, U16(b), b[4..]);
                break;
            default:
                Unknown++;
                return;
        }
        Recognized++;
    }

    private void Event(HciAnalyzerPacket p, ReadOnlySpan<byte> b)
    {
        int? handle = null;
        var detail = $"event=0x{b[0]:x2}";
        string name = (b[0], b[1]) switch
        {
            (3, 11) => "hci_connection_complete", (5, 4) => "hci_disconnection_complete",
            (6, 3) => "hci_authentication_complete", (8, 4) => "hci_encryption_change",
            (0x36, 7) => "hci_simple_pairing_complete",
            (0x0e, _) => "hci_command_complete", (0x0f, _) => "hci_command_status", _ => "hci_event"
        };
        if (name == "hci_event" && b[0] is 3 or 5 or 6 or 8 or 0x36)
        {
            detail += " fields=undecoded";
            Unknown++;
        }
        else if (name == "hci_simple_pairing_complete")
        {
            ulong peer = Peer(b[3..]);
            foreach (var (link, address) in aclPeers)
            {
                if (link.Adapter != p.Adapter || address != peer) continue;
                if (handle.HasValue) { handle = null; break; } // ambiguous: no connection claim
                handle = link.Handle;
            }
            detail += $" status=0x{b[2]:x2} result={(b[2] == 0 ? "success" : "failure")}";
        }
        else if (b[0] is 3 or 5 or 6 or 8)
        {
            // A failed Connection Complete does not assign a connection handle.
            if (b[0] != 3 || b[2] == 0) handle = U16(b[3..]) & 0xfff;
            detail += $" status=0x{b[2]:x2}";
            if (b[0] == 5 && b[2] == 0) detail += $" reason=0x{b[5]:x2}";
            if (b[0] is 3 or 5 && b[2] == 0)
            {
                var link = (p.Adapter, Handle: U16(b[3..]) & 0xfff);
                links.Remove(link);
                aclPeers.Remove(link);
                if (b[0] == 3 && b[11] == 1 && aclPeers.Count < 256)
                    aclPeers[link] = Peer(b[5..]);
                foreach (bool rx in new[] { false, true })
                    if (fragments.Remove((p.Adapter, link.Handle, rx))) Unknown++;
            }
        }
        p.Emit("HCI", name, detail, handle);
    }

    private void Acl(HciAnalyzerPacket p, bool rx, int word, ReadOnlySpan<byte> data)
    {
        int handle = word & 0xfff;
        int boundary = (word >> 12) & 3;
        var flow = (p.Adapter, handle, rx);
        p.Emit("HCI", "hci_acl", $"pb={boundary} bytes={data.Length}", handle, rx);
        if (boundary == 1)
        {
            if (!fragments.Remove(flow, out var f) || data.Length > f.Data.Length - f.Written)
            { Unknown++; return; }
            data.CopyTo(f.Data.AsSpan(f.Written));
            int written = f.Written + data.Length;
            if (written == f.Data.Length) L2cap(f.First, handle, rx, f.Data);
            else fragments[flow] = f with { Written = written };
            return;
        }
        if (fragments.Remove(flow)) Unknown++;
        if (data.Length < 4) { Unknown++; return; }
        int length = U16(data) + 4;
        if (length == data.Length) L2cap(p, handle, rx, data);
        else if (length > data.Length && boundary != 3 && fragments.Count < 64)
        {
            var bytes = new byte[length];
            data.CopyTo(bytes);
            fragments[flow] = new(p, bytes, data.Length);
        }
        else Unknown++;
    }

    private void L2cap(HciAnalyzerPacket p, int handle, bool rx, ReadOnlySpan<byte> data)
    {
        if (!links.TryGetValue((p.Adapter, handle), out var profiles))
        {
            if (links.Count >= 256) { Unknown++; return; }
            links[(p.Adapter, handle)] = profiles = new();
        }
        int cid = U16(data[2..]);
        p.Emit("L2CAP", "l2cap_pdu", $"cid=0x{cid:x4} bytes={data.Length - 4}", handle, rx);
        if (!profiles.Read(p, handle, rx, cid, data[4..])) Unknown++;
    }

    internal static ushort U16(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private static ulong Peer(ReadOnlySpan<byte> address) =>
        BinaryPrimitives.ReadUInt32LittleEndian(address) | ((ulong)U16(address[4..]) << 32);
}
