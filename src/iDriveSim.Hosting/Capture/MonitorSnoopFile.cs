using System.Buffers.Binary;

namespace iDriveSim.Hosting.Capture;

// btsnoop v1, BTSNOOP_TYPE_MONITOR (2001); all multi-byte fields big endian.
// Validate the envelope only. HCI payloads are opaque, including in error paths.
internal sealed class MonitorSnoopFile : IDisposable
{
    internal const int HeaderSize = 16, RecordSize = 24, MaxPayload = ushort.MaxValue;
    internal const ulong UnixEpoch = 0x00dcddb30f2f8000;
    private readonly FileStream file;
    private readonly ushort index;
    private readonly long maxBytes;
    private long committed;
    private bool incompleteWrite;
    internal long Records { get; private set; }

    internal MonitorSnoopFile(string path, ReadOnlySpan<byte> header, ushort index, long maxBytes)
    {
        ValidateHeader(header);
        this.index = index;
        this.maxBytes = maxBytes;
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.Read,
            BufferSize = 8192, Options = FileOptions.SequentialScan
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        file = new FileStream(path, options);
        try { file.Write(header); file.Flush(); committed = HeaderSize; }
        catch { file.Dispose(); File.Delete(path); throw; }
    }

    private static void ValidateHeader(ReadOnlySpan<byte> h)
    {
        if (h.Length != HeaderSize || !h[..8].SequenceEqual("btsnoop\0"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(h[8..]) != 1 ||
            BinaryPrimitives.ReadUInt32BigEndian(h[12..]) != 2001)
            throw new InvalidDataException("Kein btsnoop v1 mit indiziertem Linux-Monitor-Linktyp.");
    }

    private int PayloadSize(ReadOnlySpan<byte> h)
    {
        uint original = BinaryPrimitives.ReadUInt32BigEndian(h);
        uint size = BinaryPrimitives.ReadUInt32BigEndian(h[4..]);
        uint flags = BinaryPrimitives.ReadUInt32BigEndian(h[8..]);
        if ((flags >> 16) != index || (flags & 0xffff) is not (2 or 3 or 4 or 5 or 6 or 7 or 18 or 19))
            throw new InvalidDataException("Fremder Index oder unerlaubter Monitor-Record.");
        var stamp = BinaryPrimitives.ReadUInt64BigEndian(h[16..]);
        if (size != original || size is 0 or > MaxPayload || stamp is < UnixEpoch or > UnixEpoch + 253402300799999999UL)
            throw new InvalidDataException("Ungültige Record-Länge oder Zeitmarke.");
        if (BinaryPrimitives.ReadUInt32BigEndian(h[12..]) != 0)
            throw new InvalidDataException("Quelle meldet verlorene Pakete.");
        return (int)size;
    }

    internal async ValueTask AppendAsync(Stream input, byte[] buffer, CancellationToken token)
    {
        await CapturePipe.ReadAsync(input, buffer.AsMemory(0, RecordSize), token).ConfigureAwait(false);
        var size = PayloadSize(buffer.AsSpan(0, RecordSize));
        if (RecordSize + size > maxBytes - committed)
            throw new InvalidDataException("Größenlimit vor dem nächsten vollständigen Record erreicht.");
        await CapturePipe.ReadAsync(input, buffer.AsMemory(RecordSize, size), token).ConfigureAwait(false);
        incompleteWrite = true;
        file.Write(buffer, 0, RecordSize + size);
        committed += RecordSize + size;
        Records++;
        incompleteWrite = false;
    }

    internal void VerifyStored()
    {
        // A failed disk write must not leave a trailing fragment, even when the
        // monitor itself sent a well-formed record. Check the actual saved file.
        file.Flush();
        if (incompleteWrite && file.Length > committed) file.SetLength(committed);
        if (file.Length != committed || committed > maxBytes)
            throw new InvalidDataException("Gespeicherte Dateilänge weicht ab.");
        file.Position = 0;
        Span<byte> h = stackalloc byte[RecordSize];
        file.ReadExactly(h[..HeaderSize]);
        ValidateHeader(h[..HeaderSize]);
        long count = 0;
        while (file.Position < committed)
        {
            file.ReadExactly(h);
            int size = PayloadSize(h);
            if (size > committed - file.Position)
                throw new InvalidDataException("Gespeicherter Record ist abgeschnitten.");
            file.Position += size;
            count++;
        }
        if (count != Records) throw new InvalidDataException("Gespeicherte Record-Anzahl weicht ab.");
    }

    public void Dispose() => file.Dispose();
}
