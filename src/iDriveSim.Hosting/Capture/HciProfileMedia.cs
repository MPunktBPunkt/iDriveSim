using System.Buffers.Binary;

namespace iDriveSim.Hosting.Capture;

internal static class HciProfileMedia
{
    private readonly record struct SbcFrame(int Frequency, int Blocks, int Mode, int Subbands, int Bitpool, int Length);

    internal static bool Read(HciAnalyzerPacket p, int handle, bool rx, ReadOnlySpan<byte> b)
    {
        if (b.Length < 12 || b[0] >> 6 != 2) return false;
        int offset = 12 + 4 * (b[0] & 15);
        if (offset > b.Length) return false;
        if ((b[0] & 0x10) != 0)
        {
            if (b.Length - offset < 4) return false;
            offset += 4 + 4 * BinaryPrimitives.ReadUInt16BigEndian(b[(offset + 2)..]);
        }
        bool padding = (b[0] & 0x20) != 0;
        if (padding && b[^1] == 0) return false;
        int end = b.Length - (padding ? b[^1] : 0);
        if (end <= offset) return false;
        var audio = b[offset..end];
        Span<SbcFrame> frames = stackalloc SbcFrame[15];
        int count = ScanSbc(audio, frames);
        var codec = count == 0 ? "codec=unknown" : $"codec=SBC frames={count}";
        p.Emit("RTP", "rtp_packet", $"pt={b[1] & 127} seq={BinaryPrimitives.ReadUInt16BigEndian(b[2..])} "
            + $"timestamp={BinaryPrimitives.ReadUInt32BigEndian(b[4..])} {codec}", handle, rx);
        for (int i = 0; i < count; i++)
        {
            var f = frames[i];
            string mode = f.Mode switch { 0 => "mono", 1 => "dual", 2 => "stereo", _ => "joint-stereo" };
            p.Emit("A2DP", "sbc_frame", $"index={i + 1} hz={f.Frequency} mode={mode} blocks={f.Blocks} "
                + $"subbands={f.Subbands} bitpool={f.Bitpool} bytes={f.Length}", handle, rx);
        }
        return count != 0;
    }

    // Validate the entire unfragmented SBC payload before emitting ANY frame.
    // RTP payload type and a single sync word are insufficient evidence of the codec.
    private static int ScanSbc(ReadOnlySpan<byte> b, Span<SbcFrame> frames)
    {
        if ((b[0] & 0xf0) != 0) return 0;
        int count = b[0] & 15;
        b = b[1..];
        for (int i = 0; i < count; i++)
        {
            if (b.Length < 4 || b[0] != 0x9c) return 0;
            int frequency = (b[1] >> 6) switch { 0 => 16000, 1 => 32000, 2 => 44100, _ => 48000 };
            int blocks = 4 * (1 + ((b[1] >> 4) & 3)), mode = (b[1] >> 2) & 3;
            int subbands = (b[1] & 1) == 0 ? 4 : 8, channels = mode == 0 ? 1 : 2, bitpool = b[2];
            if (bitpool < 2 || bitpool > 250 || bitpool > (mode <= 1 ? 16 : 32) * subbands) return 0;
            int bits = blocks * bitpool * (mode == 1 ? 2 : 1) + (mode == 3 ? subbands : 0);
            int length = 4 + subbands * channels / 2 + (bits + 7) / 8;
            if (length > b.Length) return 0;
            frames[i] = new(frequency, blocks, mode, subbands, bitpool, length);
            b = b[length..];
        }
        return b.IsEmpty ? count : 0;
    }
}
