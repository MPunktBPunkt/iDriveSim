using System.Buffers.Binary;

namespace iDriveSim.Bcl.Etch;

/// <summary>One PNG or JPEG carved out of an Etch payload. CRC is not checked.</summary>
public readonly record struct ScannedImage(byte[] Bytes, string ContentType);

/// <summary>
/// Finds PNG and JPEG blobs inside an Etch message.
/// AM icons and RHMI covers ride in mixed int-keyed maps, so this scans magic
/// bytes instead of decoding the map.
/// </summary>
public static class EtchImageScanner
{
    public const int MaxImages = 8;
    public const int MaxBytes = 1_500_000;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static IReadOnlyList<ScannedImage> Extract(ReadOnlySpan<byte> message)
    {
        var found = new List<ScannedImage>();
        var covered = new List<(int Start, int End)>();
        var index = 0;
        while (found.Count < MaxImages && index < message.Length)
        {
            var sig = IndexOf(message, index, PngSignature);
            if (sig < 0)
            {
                break;
            }

            var end = PngEnd(message, sig);
            if (end < 0)
            {
                index = sig + 1;
                continue;
            }

            var length = end - sig;
            if (length is > 0 and <= MaxBytes)
            {
                found.Add(new ScannedImage(message.Slice(sig, length).ToArray(), "image/png"));
                covered.Add((sig, end));
            }

            index = end;
        }

        index = 0;
        while (found.Count < MaxImages && index + 1 < message.Length)
        {
            var sig = IndexOf(message, index, [0xFF, 0xD8]);
            if (sig < 0)
            {
                break;
            }

            if (covered.Any(span => sig >= span.Start && sig < span.End))
            {
                index = sig + 2;
                continue;
            }

            var end = JpegEnd(message, sig);
            if (end < 0)
            {
                index = sig + 2;
                continue;
            }

            found.Add(new ScannedImage(message.Slice(sig, end - sig).ToArray(), "image/jpeg"));
            index = end;
        }

        return found;
    }

    private static int PngEnd(ReadOnlySpan<byte> message, int start)
    {
        var pos = start + PngSignature.Length;
        if (!TryReadChunk(message, pos, out var length, out var type) || type != "IHDR")
        {
            return -1;
        }

        pos += 12 + length;
        for (var chunks = 0; chunks < 64; chunks++)
        {
            if (!TryReadChunk(message, pos, out length, out type))
            {
                return -1;
            }

            pos += 12 + length;
            if (type == "IEND")
            {
                return pos;
            }
        }

        return -1;
    }

    private static bool TryReadChunk(ReadOnlySpan<byte> message, int pos, out int length, out string type)
    {
        length = 0;
        type = "";
        if (pos < 0 || pos + 12 > message.Length)
        {
            return false;
        }

        var declared = BinaryPrimitives.ReadUInt32BigEndian(message.Slice(pos, 4));
        if (declared > MaxBytes || pos + 12 + (int)declared > message.Length)
        {
            return false;
        }

        length = (int)declared;
        type = System.Text.Encoding.ASCII.GetString(message.Slice(pos + 4, 4));
        return true;
    }

    /// <summary>SOI through EOI, only when a SOF marker is present.</summary>
    private static int JpegEnd(ReadOnlySpan<byte> message, int start)
    {
        if (start + 3 >= message.Length || message[start] != 0xFF || message[start + 1] != 0xD8)
        {
            return -1;
        }

        var pos = start + 2;
        var sof = false;
        for (var markers = 0; markers < 256 && pos + 1 < message.Length; markers++)
        {
            if (message[pos] != 0xFF)
            {
                return -1;
            }

            while (pos < message.Length && message[pos] == 0xFF)
            {
                pos++;
            }

            if (pos >= message.Length)
            {
                return -1;
            }

            var marker = message[pos++];
            if (marker == 0xD9)
            {
                var size = pos - start;
                return sof && size >= 16 && size <= MaxBytes ? pos : -1;
            }

            if (marker is 0xD8 or 0x00 || marker is >= 0xD0 and <= 0xD7)
            {
                if (marker is >= 0xD0 and <= 0xD7)
                {
                    continue;
                }

                return -1;
            }

            if (pos + 1 >= message.Length)
            {
                return -1;
            }

            var segment = (message[pos] << 8) | message[pos + 1];
            if (segment < 2 || pos + segment > message.Length)
            {
                return -1;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3
                or 0xC5 or 0xC6 or 0xC7
                or 0xC9 or 0xCA or 0xCB
                or 0xCD or 0xCE or 0xCF)
            {
                sof = true;
            }

            if (marker == 0xDA)
            {
                pos += segment;
                while (pos + 1 < message.Length)
                {
                    if (message[pos] != 0xFF)
                    {
                        pos++;
                        continue;
                    }

                    if (message[pos + 1] == 0x00)
                    {
                        pos += 2;
                        continue;
                    }

                    break;
                }

                continue;
            }

            pos += segment;
        }

        return -1;
    }

    private static int IndexOf(ReadOnlySpan<byte> message, int start, ReadOnlySpan<byte> needle)
    {
        for (var i = Math.Max(start, 0); i + needle.Length <= message.Length; i++)
        {
            if (message.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return -1;
    }
}
