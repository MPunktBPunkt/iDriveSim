using System.Buffers.Binary;
using System.ComponentModel;

namespace iDriveSim.Hosting.Capture;

/// <summary>Reads one selected, completed capture. No adapter access and no raw payload output.</summary>
public static class HciAnalyzer
{
    public static Task<string> AnalyzeAsync(string path, Action<CaptureEvent> emit, CancellationToken ct) =>
        AnalyzeAsync(path, emit, ct, localHeadUnit: false);

    // A filename (especially the role name of a relay adapter) is not evidence of endpoint identity.
    public static async Task<string> AnalyzeAsync(string path, Action<CaptureEvent> emit, CancellationToken ct,
        bool localHeadUnit)
    {
        ArgumentNullException.ThrowIfNull(emit);
        ct.ThrowIfCancellationRequested();
        var observed = new HashSet<string>();
        void Report(CaptureEvent e)
        {
            observed.Add(e.Layer);
            if (e.Name == "sbc_frame") observed.Add("SBC");
            emit(e);
        }
        string Coverage()
        {
            string[] layers = ["HCI", "L2CAP", "RFCOMM", "SDP", "AVRCP", "AVDTP", "A2DP", "RTP", "SBC"];
            return "; not-observed=" + string.Join(",", layers.Except(observed).DefaultIfEmpty("none"));
        }
        path = Path.GetFullPath(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.SequentialScan | FileOptions.Asynchronous);
        byte[] header = new byte[16];
        await file.ReadExactlyAsync(header, ct);
        uint link = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));
        bool native = header.AsSpan(0, 8).SequenceEqual("btsnoop\0"u8)
            && BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8)) == 1 && link is 1001 or 1002 or 2001;
        string? status = null;
        if (native)
        {
            var packets = new HciAnalyzerPackets();
            byte[] record = new byte[24];
            byte[] payload = Array.Empty<byte>();
            long number = 0;
            uint previousDrops = 0;
            int gaps = 0;
            while (file.Position < file.Length)
            {
                ct.ThrowIfCancellationRequested();
                await file.ReadExactlyAsync(record, ct);
                uint original = BinaryPrimitives.ReadUInt32BigEndian(record);
                uint included = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(4));
                uint flags = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(8));
                uint drops = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(12));
                if (included > original || included > 1024 * 1024)
                    throw new InvalidDataException($"Invalid btsnoop length at packet {number + 1}.");
                if (payload.Length < included) payload = new byte[included];
                await file.ReadExactlyAsync(payload.AsMemory(0, (int)included), ct);
                // btsnoop timestamps are microseconds since its epoch, not Unix time.
                // 0x00e03ab44a676000 is the offset to 2000, not to 1970.
                long micros = BinaryPrimitives.ReadInt64BigEndian(record.AsSpan(16)) - 0x00dcddb30f2f8000L;
                var utc = DateTimeOffset.UnixEpoch.AddTicks(checked(micros * 10));
                int adapter = link == 2001 ? (int)(flags >> 16) : 0;
                var packet = new HciAnalyzerPacket(utc, ++number, adapter, Report, localHeadUnit);
                if (drops != previousDrops || included != original)
                {
                    gaps++;
                    packets.Clear();
                    packet.Emit("Capture", "capture_gap", $"drops={drops} captured={included} original={original}");
                    previousDrops = drops;
                    if (included != original) continue;
                }
                packets.Read(packet, link, flags, payload.AsSpan(0, (int)included));
            }
            // A valid header is sufficient to prove an empty file, not an inactive adapter.
            if (number == 0) return $"native-btsnoop/1 link={link} packets=0 (0 records; header-only)" + Coverage();
            if (packets.Recognized > 0)
                status = $"native-btsnoop/1 link={link} packets={number} capture-gaps={gaps} "
                    + $"unknown-or-incomplete={packets.Unknown} incomplete-acl={packets.Pending}";
        }

        try
        {
            string shark = await HciAnalyzerTshark.ReadAsync(path, Report, ct, supplement: status != null, localHeadUnit);
            return (status == null ? shark : $"{status}; {shark}") + Coverage();
        }
        catch (Exception ex) when (ex is Win32Exception or HciAnalyzerTshark.DecoderException)
        {
            string reason = ex is Win32Exception ? "unavailable" : ex.Message;
            if (status == null) throw new InvalidDataException($"No usable Bluetooth decoder: TShark {reason}.", ex);
            return $"{status}; TShark {reason}; coverage=partial (native profile metadata only)" + Coverage();
        }
    }
}

internal readonly record struct HciAnalyzerPacket(DateTimeOffset Utc, long Number, int Adapter,
    Action<CaptureEvent> Sink, bool LocalHeadUnit)
{
    internal void Emit(string layer, string name, string detail, int? handle = null, bool? rx = null)
    {
        string direction = rx == null ? "internal" : !LocalHeadUnit ? "unknown" :
            rx.Value ? "phone-to-hu" : "hu-to-phone";
        if (rx != null) detail = $"acl={(rx.Value ? "rx" : "tx")} {detail}";
        Sink(new(Utc, direction, layer, name, detail,
            handle.HasValue ? $"hci{Adapter}/0x{handle:x3}" : null, $"packet:{Number}", "native-btsnoop/1"));
    }
}
