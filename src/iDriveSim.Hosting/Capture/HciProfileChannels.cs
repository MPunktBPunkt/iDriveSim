using System.Buffers.Binary;
using static iDriveSim.Hosting.Capture.HciAnalyzerPackets;

namespace iDriveSim.Hosting.Capture;

// One instance per adapter + ACL handle, discarded on connection/disconnection or capture loss.
internal sealed class HciProfileChannels
{
    private sealed record Channel(int Psm, int TxCid, int RxCid, bool Media = false, bool Signalling = false);
    private readonly Dictionary<(bool Rx, int Id), (int Psm, int Scid)> requests = new();
    private readonly Dictionary<(bool Rx, int Id), (int Dcid, int Scid, long Packet)> disconnects = new();
    private readonly Dictionary<(bool Rx, int Dest), Channel> channels = new();
    private readonly HashSet<(bool Rx, int Label)> pendingOpen = new();
    private Channel? avdtp;
    private int acceptedOpens;

    internal bool Read(HciAnalyzerPacket p, int handle, bool rx, int cid, ReadOnlySpan<byte> b)
    {
        if (cid == 1) return Signal(p, handle, rx, b);
        if (!channels.TryGetValue((rx, cid), out var channel)) return false;
        switch (channel.Psm)
        {
            case 1 when b.Length >= 5 && BinaryPrimitives.ReadUInt16BigEndian(b[3..]) == b.Length - 5:
                var procedure = b[0] switch { 2 => "service-search-request", 3 => "service-search-response",
                    4 => "service-attribute-request", 5 => "service-attribute-response",
                    6 => "service-search-attribute-request", 7 => "service-search-attribute-response", _ => "other" };
                p.Emit("SDP", "sdp_pdu", $"pdu=0x{b[0]:x2} procedure={procedure} transaction={BinaryPrimitives.ReadUInt16BigEndian(b[1..])}", handle, rx);
                return true;
            case 3 when b.Length >= 4 && (b[0] & 1) != 0:
                bool extended = (b[2] & 1) == 0;
                int header = extended ? 4 : 3;
                int length = (b[2] >> 1) | (extended ? b[3] << 7 : 0);
                int extra = b.Length - header - length - 1; // trailing FCS not included in the length
                if (extra != 0 && !(extra == 1 && b[1] == 0xff)) return false; // optional UIH credit octet
                int dlci = b[0] >> 2;
                var type = (b[1] & 0xef) switch
                {
                    0xef => "UIH", 0x2f => "SABM", 0x63 => "UA", 0x43 => "DISC", 0x0f => "DM", _ => "unknown"
                };
                p.Emit("RFCOMM", "rfcomm_frame", $"type={type} dlci={dlci} channel={dlci >> 1} bytes={length}", handle, rx);
                return true;
            case 0x17 or 0x1b:
                return Avrcp(p, handle, rx, cid, channel.Psm == 0x1b, b);
            case 0x19 when channel.Signalling:
                return Avdtp(p, handle, rx, b);
            case 0x19 when channel.Media:
                return HciProfileMedia.Read(p, handle, rx, b);
            default:
                return false;
        }
    }

    private bool Signal(HciAnalyzerPacket p, int h, bool rx, ReadOnlySpan<byte> b)
    {
        while (b.Length >= 4)
        {
            int code = b[0], id = b[1], length = U16(b[2..]);
            if (length > b.Length - 4) return false;
            var args = b.Slice(4, length);
            switch (code)
            {
                case 2 when length == 4:
                    int psm = U16(args), scid = U16(args[2..]);
                    requests[(rx, id)] = (psm, scid);
                    p.Emit("L2CAP", "l2cap_connect_request", $"id={id} psm=0x{psm:x4} scid=0x{scid:x4}", h, rx);
                    break;
                case 3 when length == 8:
                    int dcid = U16(args), source = U16(args[2..]), result = U16(args[4..]);
                    p.Emit("L2CAP", "l2cap_connect_response", $"id={id} dcid=0x{dcid:x4} scid=0x{source:x4} result={result}", h, rx);
                    if (result != 1 && requests.Remove((!rx, id), out var req) && result == 0
                        && req.Scid == source && dcid >= 0x40 && source >= 0x40)
                    {
                        var c = new Channel(req.Psm, rx ? dcid : source, rx ? source : dcid);
                        // CID reuse is stronger evidence than an older mapping; retire both halves.
                        if (channels.TryGetValue((false, c.TxCid), out var oldTx)) Retire(oldTx);
                        if (channels.TryGetValue((true, c.RxCid), out var oldRx)) Retire(oldRx);
                        if (req.Psm == 0x19 && avdtp == null) avdtp = c = c with { Signalling = true };
                        else if (req.Psm == 0x19 && acceptedOpens > 0) { acceptedOpens--; c = c with { Media = true }; }
                        channels[(false, c.TxCid)] = channels[(true, c.RxCid)] = c;
                        if (c.Media) p.Emit("A2DP", "a2dp_media_channel", $"dcid=0x{dcid:x4} scid=0x{source:x4}", h, rx);
                    }
                    break;
                case 6 when length == 4:
                case 7 when length == 4:
                    bool reqRx = code == 6 ? rx : !rx;
                    int dest = U16(args), src = U16(args[2..]);
                    string close = $"id={id} dcid=0x{dest:x4} scid=0x{src:x4}";
                    bool matched = false;
                    if (code == 6)
                        disconnects[(rx, id)] = (dest, src, p.Number);
                    else if (disconnects.TryGetValue((!rx, id), out var request)
                        && request.Dcid == dest && request.Scid == src)
                    {
                        matched = true;
                        close += $" request=packet:{request.Packet}";
                        disconnects.Remove((!rx, id));
                    }
                    else close += " request=unresolved";
                    p.Emit("L2CAP", code == 6 ? "l2cap_disconnect_request" : "l2cap_disconnect_response", close, h, rx);
                    // A matched response confirms the request; it must not close a reused CID again.
                    if (!matched && channels.TryGetValue((reqRx, dest), out var closing)
                        && channels.TryGetValue((!reqRx, src), out var other)
                        && ReferenceEquals(closing, other))
                        Retire(closing);
                    break;
            }
            b = b[(4 + length)..];
        }
        return b.IsEmpty;
    }

    private void Retire(Channel c)
    {
        channels.Remove((false, c.TxCid));
        channels.Remove((true, c.RxCid));
        if (ReferenceEquals(c, avdtp)) { avdtp = null; pendingOpen.Clear(); acceptedOpens = 0; }
    }

    private bool Avdtp(HciAnalyzerPacket p, int h, bool rx, ReadOnlySpan<byte> b)
    {
        if (b.Length < 2 || (b[0] & 0x0c) != 0 || (b[1] & 0xc0) != 0) return false;
        int label = b[0] >> 4, message = b[0] & 3, signal = b[1];
        string kind = message switch { 0 => "command", 1 => "general-reject", 2 => "accept", _ => "reject" };
        string name = signal switch
        {
            1 => "discover", 2 => "get_capabilities", 3 => "set_configuration",
            4 => "get_configuration", 5 => "reconfigure", 6 => "open", 7 => "start",
            8 => "close", 9 => "suspend", 10 => "abort", 12 => "get_all_capabilities",
            13 => "delay_report", _ => "signal"
        };
        p.Emit("AVDTP", $"avdtp_{name}", $"signal={signal} message={kind} label={label}", h, rx);
        if (signal == 6)
        {
            if (message == 0 && b.Length == 3) pendingOpen.Add((rx, label));
            else if (message != 0 && pendingOpen.Remove((!rx, label)) && message == 2 && b.Length == 2)
                acceptedOpens++;
        }
        if (signal == 3 && message == 0 && b.Length >= 4)
        {
            var caps = b[4..];
            while (caps.Length >= 2 && caps[1] <= caps.Length - 2)
            {
                if (caps[0] == 7 && caps[1] >= 2 && caps[2] >> 4 == 0)
                    p.Emit("A2DP", "a2dp_codec_configuration", $"audioCodec=0x{caps[3]:x2} phase=requested", h, rx);
                caps = caps[(2 + caps[1])..];
            }
        }
        return true;
    }

    private static bool Avrcp(HciAnalyzerPacket p, int h, bool rx, int cid, bool browsing, ReadOnlySpan<byte> b)
    {
        // Only single AVCTP packets contain a complete profile message.
        if (!b.IsEmpty && (b[0] & 0x0c) != 0)
        {
            p.Emit("AVCTP", "avctp_fragment", $"cid=0x{cid:x4} label={b[0] >> 4} fields=undecoded", h, rx);
            return false;
        }
        if (b.Length < 6 || (b[0] & 0x0d) != 0 || BinaryPrimitives.ReadUInt16BigEndian(b[1..]) != 0x110e)
            return false;
        string kind = (b[0] & 2) != 0 ? "response" : "command";
        if (browsing)
            p.Emit("AVRCP", "avrcp_browsing", $"pdu=0x{b[3]:x2} message={kind}", h, rx);
        else if (b[5] == 0x7c && b.Length >= 8 && b[7] == b.Length - 8)
        {
            int op = b[6] & 0x7f;
            string key = op switch { 0x44 => "play", 0x45 => "stop", 0x46 => "pause",
                0x48 => "rewind", 0x49 => "fast-forward", 0x4b => "next", 0x4c => "previous", _ => "other" };
            p.Emit("AVRCP", "avrcp_media_key", $"key={key} op=0x{op:x2} state={((b[6] & 0x80) == 0 ? "pressed" : "released")} message={kind}", h, rx);
        }
        else if (b[5] == 0 && b.Length >= 10 && b[6] == 0 && b[7] == 0x19 && b[8] == 0x58)
            return HciAvrcpMetadata.Read(p, h, rx, cid, b);
        else p.Emit("AVRCP", "avrcp_control", $"opcode=0x{b[5]:x2} message={kind}", h, rx);
        return true;
    }
}
