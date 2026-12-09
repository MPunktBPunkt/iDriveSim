namespace iDriveSim.Hosting.Capture;

/// <summary>One run, one byte budget across both directions and all TCP connections.</summary>
internal sealed class CaptureBridgeWriter : IDisposable
{
    private const int MaxOpenConnections = 16;
    internal const string Inbound = "phone-to-hu", Outbound = "hu-to-phone";
    private readonly string _directory;
    private readonly Action<CaptureEvent> _emit;
    private readonly Action<string> _gap;
    private readonly Dictionary<string, Connection> _connections = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private long _remaining;
    private bool _failed, _disposed;

    public CaptureBridgeWriter(string directory, long maxBytes, Action<CaptureEvent> emit, Action<string> gap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        _directory = directory;
        _remaining = maxBytes;
        _emit = emit;
        _gap = gap;
    }

    private sealed class RawFile(string name)
    {
        public readonly string Name = name;
        public FileStream? Stream;
        public long Length;
        // The relay can keep this TCP connection across phone epochs. Only store changes,
        // not one entry per chunk; delayed decoder events point back to their first byte.
        private readonly List<(long Offset, string Origin)> _sources = [];

        public string NoteSource(string origin)
        {
            if (_sources.Count == 0 || _sources[^1].Origin != origin)
                _sources.Add((Length, origin));
            return _sources[^1].Origin;
        }

        public string SourceAt(string reference)
        {
            int low = 0, high = _sources.Count;
            if (high > 1)
            {
                var span = reference.AsSpan(Name.Length + 1);
                var offset = long.Parse(span[..span.IndexOf('+')], System.Globalization.CultureInfo.InvariantCulture);
                while (low + 1 < high)
                {
                    int mid = low + (high - low) / 2;
                    if (_sources[mid].Offset <= offset) low = mid;
                    else high = mid;
                }
            }
            return _sources[low].Origin;
        }
    }

    private sealed class Connection
    {
        public readonly RawFile Phone, Hu;
        public readonly BridgeDecoder Decoder;
        public readonly string Id;
        public string Origin;

        public Connection(string key, string origin, Action<CaptureEvent> emit)
        {
            // A transport's opaque name is never a path component.
            Id = Guid.TryParseExact(key, "N", out _) || Guid.TryParseExact(key, "D", out _) ? key : Guid.NewGuid().ToString("N");
            Phone = new($"raw/{Id}.{Inbound}.bin");
            Hu = new($"raw/{Id}.{Outbound}.bin");
            Origin = origin;
            Decoder = new(Id, e => emit(e with
            {
                Origin = e.Reference == null ? Origin : (e.Direction == Inbound ? Phone : Hu).SourceAt(e.Reference)
            }));
        }
    }

    public void Data(string key, string origin, string direction, byte[] bytes, DateTimeOffset utc)
    {
        lock (_gate)
        {
            if (_disposed || _failed || bytes.Length == 0) return;
            try
            {
                if (direction is not (Inbound or Outbound)) { Fail("Unbekannte Bridge-Richtung."); return; }
                int count = (int)Math.Min(_remaining, bytes.Length);
                if (count > 0)
                {
                    string source = "bridge-wire/1:" + origin;
                    if (!_connections.TryGetValue(key, out var conn))
                    {
                        if (_connections.Count >= MaxOpenConnections) { Fail("Limit offener Bridge-Verbindungen erreicht."); return; }
                        Directory.CreateDirectory(Path.Combine(_directory, "raw"));
                        _connections.Add(key, conn = new(key, source, _emit));
                    }
                    WriteChunk(conn, direction, source, bytes.AsSpan(0, count), utc);
                }
                if (count < bytes.Length) Fail("Gesamtlimit für Bridge-Rohbytes erreicht.");
            }
            catch (Exception ex) { Fail($"Bridge-Aufzeichnung unterbrochen ({ex.GetType().Name})."); }
        }
    }

    private void WriteChunk(Connection conn, string direction, string source, ReadOnlySpan<byte> bytes, DateTimeOffset utc)
    {
        var raw = direction == Inbound ? conn.Phone : conn.Hu;
        conn.Origin = raw.NoteSource(source);
        raw.Stream ??= new(Path.Combine(_directory, raw.Name), FileMode.CreateNew, FileAccess.Write, FileShare.Read, bufferSize: 1);
        long offset = raw.Length;
        try
        {
            // Unbuffered at the FileStream level: do not advertise a write still in a managed buffer.
            raw.Stream.Write(bytes);
            _emit(new(utc, direction, "bridge", "bridge_chunk", $"bytes={bytes.Length}", conn.Id,
                FormattableString.Invariant($"{raw.Name}@{offset}+{bytes.Length}"), conn.Origin));
        }
        catch
        {
            // Roll a partial write or unindexed chunk back to its last committed offset.
            try { raw.Stream.SetLength(offset); }
            catch (Exception ex)
            {
                Fail($"Rücksetzen von {raw.Name} fehlgeschlagen ({ex.GetType().Name}); nur die ersten {offset} Bytes sind belegt.");
            }
            throw;
        }
        raw.Length += bytes.Length;
        _remaining -= bytes.Length;
        conn.Decoder.Feed(direction, bytes, offset, utc, raw.Name);
    }

    public void End(string key, DateTimeOffset utc)
    {
        lock (_gate)
            if (!_disposed && _connections.Remove(key, out var conn)) Close(conn, utc, "connection-end");
    }

    private void Close(Connection conn, DateTimeOffset utc, string reason)
    {
        try { conn.Decoder.Finish(); }
        catch (Exception ex) { Fail($"Bridge-Dekodierung nicht vollständig abgeschlossen ({ex.GetType().Name})."); }
        CloseFile(conn.Phone);
        CloseFile(conn.Hu);
        try { _emit(new(utc, "internal", "bridge", "bridge_end", $"reason={reason}", conn.Id, Origin: conn.Origin)); }
        catch (Exception ex) { Fail($"Bridge-Ende nicht protokolliert ({ex.GetType().Name})."); }
    }

    private void CloseFile(RawFile raw)
    {
        if (raw.Stream is not { } stream) return;
        try { stream.Flush(flushToDisk: true); }
        catch (Exception ex) { Fail($"Bridge-Rohdatei nicht auf Datenträger bestätigt ({ex.GetType().Name})."); }
        try { stream.Dispose(); }
        catch (Exception ex) { Fail($"Bridge-Rohdatei nicht sauber geschlossen ({ex.GetType().Name})."); }
    }

    private void Fail(string reason)
    {
        if (_failed) return;
        _failed = true; // Permanent for this run, even if the notification itself fails.
        try { _gap(reason); }
        catch (Exception) { /* Observability must not affect the transport or resource cleanup. */ }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            var utc = DateTimeOffset.UtcNow;
            foreach (var conn in _connections.Values) Close(conn, utc, "capture-stop");
            _connections.Clear();
        }
    }
}
