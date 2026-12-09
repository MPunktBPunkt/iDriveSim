using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace iDriveSim.Hosting.Capture;

/// <summary>Single writer; Recent and Issue may be read concurrently. Add throws IOException
/// for a rejected event. Complete returns the report text even on output I/O failure; check
/// Issue afterwards before publishing the final status. Never appends to existing artifacts.</summary>
internal sealed class CaptureJournal : IDisposable
{
    private const int MaxIndexEntries = 1_000_000, RecentLimit = 200, MaxEventChars = 16_384;
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
    private readonly string directory, runId, spoolPath;
    private readonly long maxBytes;
    private readonly FileStream spool;
    // At most 24 bytes per accepted event (excluding List capacity). No retained payloads in the index.
    private readonly record struct Entry(long UtcTicks, long Offset, int Length);
    private readonly List<Entry> index = [];
    private readonly PriorityQueue<CaptureEvent, (long Ticks, int Sequence)> recent = new();
    private readonly CaptureJournalDiagnosis diagnosis = new();
    private long size, rejected;
    private bool disposed, spoolFailed, ordered = true, keepSpool, ownSpool = true;
    private string? report;
    private string? issue;
    public string? Issue => Volatile.Read(ref issue);

    public CaptureJournal(string directory, string runId, long maxEventBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEventBytes);
        if (runId.Length > 256) throw new ArgumentOutOfRangeException(nameof(runId));
        this.directory = directory;
        this.runId = runId;
        maxBytes = maxEventBytes;
        spoolPath = Path.Combine(directory, $".journal-{Guid.NewGuid():N}.spool");
        spool = new(spoolPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536);
    }

    public void Add(CaptureEvent e)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (report != null) throw new InvalidOperationException("Journal bereits abgeschlossen.");
        ArgumentNullException.ThrowIfNull(e);
        if (spoolFailed) throw Reject("Journalspool nach Schreibfehler geschlossen.");
        if (size >= maxBytes) throw Reject("Byte-Limit für events.jsonl erreicht.");
        if (index.Count >= MaxIndexEntries) throw Reject("Journalindex-Limit erreicht.");
        if ((long)e.Detail.Length + e.Direction.Length + e.Layer.Length + e.Name.Length +
            (e.Connection?.Length ?? 0) + (e.Reference?.Length ?? 0) + (e.Origin?.Length ?? 0) > MaxEventChars)
            throw Reject("Einzelereignis überschreitet das Journal-Limit.");

        e = CaptureJournalDiagnosis.MetadataOnly(e) with { Utc = e.Utc.ToUniversalTime() };
        int sequence = index.Count + 1;
        bool hostTime = CaptureJournalDiagnosis.IsHciPacket(e);
        byte[] line = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1, runId, sequence, utc = e.Utc,
            direction = e.Direction, layer = e.Layer, name = e.Name, detail = e.Detail,
            connection = e.Connection, reference = e.Reference, origin = e.Origin,
            clockBasis = hostTime ? "hci-host-utc" : "dotnet-utc",
            clockUncertainty = hostTime ? "HCI recorder handshake if available; queue latency unknown" : "not measured"
        }, Json);
        int length = line.Length + 1; // UTF-8, no BOM, exactly one LF per complete event
        if (length > maxBytes - size) throw Reject("Byte-Limit für events.jsonl erreicht.");
        try
        {
            spool.Write(line);
            spool.WriteByte((byte)'\n');
        }
        catch (Exception ex) when (FileError(ex))
        {
            spoolFailed = true; // index only covers complete records, not the failed tail
            throw Reject("Journalspool konnte nicht vollständig geschrieben werden.", ex);
        }
        if (index.Count != 0 && index[^1].UtcTicks > e.Utc.UtcTicks) ordered = false;
        index.Add(new(e.Utc.UtcTicks, size, length));
        size += length;
        diagnosis.Observe(e, sequence);
        lock (recent)
        {
            if (recent.Count < RecentLimit) recent.Enqueue(e, (e.Utc.UtcTicks, sequence));
            else recent.EnqueueDequeue(e, (e.Utc.UtcTicks, sequence));
        }
    }

    public IReadOnlyList<CaptureEvent> Recent()
    {
        lock (recent)
            return recent.UnorderedItems.OrderBy(item => item.Priority).Select(item => item.Element).ToArray();
    }

    public string Complete(CaptureStatus final, string decoderStatus)
    {
        if (report != null) return report;
        ObjectDisposedException.ThrowIf(disposed, this);
        int published = 0;
        try
        {
            spool.Flush();
            if (spoolFailed) spool.SetLength(size);
            if (ordered)
            {
                // No second copy on a full disk when the spool is already the requested timeline.
                spool.Dispose();
                File.Move(spoolPath, Path.Combine(directory, "events.jsonl"));
                ownSpool = false;
                published = index.Count;
            }
            else
            {
                index.Sort(static (a, b) => a.UtcTicks != b.UtcTicks
                    ? a.UtcTicks.CompareTo(b.UtcTicks) : a.Offset.CompareTo(b.Offset));
                Publish(ref published);
            }
        }
        catch (Exception ex) when (FileError(ex))
        {
            keepSpool = index.Count > 0;
            Note("events.jsonl nicht vollständig publiziert.");
        }
        CloseSpool();

        string Render() => diagnosis.Render(runId, final, decoderStatus, Issue, rejected, index.Count, published)
            + (keepSpool ? $"\nZur Wiederherstellung: `{Path.GetFileName(spoolPath)}` in Eingangsreihenfolge (nach E/A-Fehler nur vollständige Zeilen verwenden).\n" : "");
        report = Render();
        try
        {
            using var file = new FileStream(Path.Combine(directory, "diagnose.md"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            file.Write(Encoding.UTF8.GetBytes(report));
        }
        catch (Exception ex) when (FileError(ex))
        {
            Note("diagnose.md konnte nicht vollständig geschrieben werden.");
            report = Render() + "\nDateibericht nicht gespeichert oder unvollständig; dies ist die In-Memory-Fassung.\n";
        }
        index.Clear();
        index.TrimExcess();
        return report;
    }

    private void Publish(ref int published)
    {
        // A bounded second file while merging; *each* file is <= maxBytes. Coalesce consecutive
        // records: ordinary, in-order traffic takes one read/write per ~64 KiB, not per packet.
        using var output = new FileStream(Path.Combine(directory, "events.jsonl"), FileMode.CreateNew,
            FileAccess.Write, FileShare.Read, 1, FileOptions.SequentialScan);
        var buffer = new byte[65536];
        long committed = 0;
        try
        {
            while (published < index.Count)
            {
                var first = index[published];
                int n = 1, length = first.Length;
                if (buffer.Length < length) buffer = new byte[length]; // bounded by MaxEventChars and escaping
                while (published + n < index.Count)
                {
                    var next = index[published + n];
                    if (next.Offset != first.Offset + length || next.Length > buffer.Length - length) break;
                    length += next.Length;
                    n++;
                }
                if (length > maxBytes - committed) throw new IOException("Ausgabelimit erreicht.");
                spool.Position = first.Offset;
                spool.ReadExactly(buffer.AsSpan(0, length));
                output.Write(buffer, 0, length);
                committed += length;
                published += n;
            }
            output.Flush();
        }
        catch (Exception ex) when (FileError(ex))
        {
            // A short write must not leave a malformed final JSON object in an otherwise usable prefix.
            output.SetLength(committed);
            throw;
        }
    }

    private IOException Reject(string reason, Exception? inner = null)
    {
        rejected++;
        Note(reason);
        return new IOException(reason, inner);
    }

    private void Note(string reason) => Interlocked.CompareExchange(ref issue, reason, null);
    private static bool FileError(Exception ex) => ex is IOException or UnauthorizedAccessException;
    private void CloseSpool()
    {
        try { spool.Dispose(); }
        catch (Exception ex) when (FileError(ex)) { Note("Journalspool nicht sauber geschlossen."); }
        if (!ownSpool || keepSpool) return;
        try { File.Delete(spoolPath); ownSpool = false; }
        catch (Exception ex) when (FileError(ex)) { Note("Temporäre Journalspool nicht entfernt."); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        CloseSpool();
    }
}
