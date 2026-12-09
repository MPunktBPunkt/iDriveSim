using System.Threading.Channels;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting.Capture;

internal sealed class CaptureRun
{
    private sealed record Work(string? Key, string? Origin, string? Direction, byte[]? Data, DateTimeOffset Utc, CaptureEvent? Event);
    // At most ~8 MiB of raw buffers; TryWrite never waits for the disk or a free slot.
    private readonly Channel<Work> queue = Channel.CreateBounded<Work>(new BoundedChannelOptions(512)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    private const int ChunkSize = 16 * 1024;
    private readonly object gate = new();
    private readonly CancellationTokenSource stop = new();
    private readonly CaptureJournal journal;
    private readonly CaptureBridgeWriter bridge;
    private readonly List<string> notes = [];
    private readonly HashSet<string> origins = new(StringComparer.Ordinal);
    private readonly string hciPath, adapter;
    private readonly DateTimeOffset started = DateTimeOffset.UtcNow;
    private DateTimeOffset sealedAt, gapAt;
    private readonly long maxRawBytes, maxEventBytes;
    private readonly Task worker, hci;
    private CaptureStatus status;
    private bool sealedRun, bridgeCut, sawBridge;
    private string? gap, report;
    private string decoder = "nicht dekodiert: keine bestätigte HCI-Datei";
    public CaptureStatus Status { get { lock (gate) return status; } }
    public string? Report => Volatile.Read(ref report);
    public IReadOnlyList<CaptureEvent> Recent() => journal.Recent();

    internal CaptureRun(string id, string directory, bool realBluetooth, BlueZHostOptions options, long maxRawBytes, long maxEventBytes,
        Func<BlueZHostOptions, string, long, Action<string, string>, CancellationToken, Task>? recordHci = null)
    {
        this.maxRawBytes = maxRawBytes;
        this.maxEventBytes = maxEventBytes;
        adapter = options.AdapterAddress;
        hciPath = Path.Combine(directory, "raw", "adapter.btsnoop");
        status = new(id, "recording", realBluetooth ? "starting" : "unavailable", "waiting", directory, 0, null);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRawBytes);
        journal = new(directory, id, maxEventBytes);
        // WriteChunk must be able to roll back a chunk that has no replay index.
        bridge = new(directory, maxRawBytes, journal.Add, BridgeGap);
        try { Manifest(null); }
        catch { journal.Dispose(); bridge.Dispose(); stop.Dispose(); throw; }
        worker = Task.Run(ConsumeAsync);
        if (realBluetooth)
            hci = Task.Run(() => (recordHci ?? HciRecorder.RunAsync)(options, hciPath, maxRawBytes, Source, stop.Token));
        else
        {
            Source("unavailable", "Real-BT deaktiviert; keine HCI-Quelle angefordert.");
            hci = Task.CompletedTask;
        }
    }

    public void Bytes(string key, string origin, string direction, ReadOnlyMemory<byte> data)
    {
        var utc = DateTimeOffset.UtcNow;
        lock (gate)
        {
            if (sealedRun || bridgeCut) return;
            while (!data.IsEmpty)
            {
                var part = data[..Math.Min(ChunkSize, data.Length)];
                if (!queue.Writer.TryWrite(new(key, origin, direction, part.ToArray(), utc, null)))
                {
                    BridgeGap("Bridge-Warteschlange voll; nach dem letzten gespeicherten Präfix keine weiteren Bytes übernommen.");
                    return;
                }
                data = data[part.Length..];
            }
        }
    }

    public void End(string key)
    {
        lock (gate)
            if (!sealedRun && !bridgeCut && !queue.Writer.TryWrite(new(key, null, null, null, DateTimeOffset.UtcNow, null)))
                BridgeGap("Bridge-Verbindungsende wegen voller Warteschlange nicht erfasst.");
    }

    private void BridgeGap(string reason)
    {
        lock (gate)
        {
            if (bridgeCut) return;
            bridgeCut = true;
            gap = reason;
            gapAt = DateTimeOffset.UtcNow;
            notes.Add(reason);
            status = status with { Bridge = "partial" };
            Drop(reason);
        }
    }

    private void Drop(string reason)
    {
        lock (gate) status = status with { Dropped = status.Dropped + 1, Issue = status.Issue ?? reason };
    }

    public bool Offer(CaptureEvent e)
    {
        lock (gate)
        {
            if (sealedRun) return false;
            return EnqueueEvent(e);
        }
    }

    private bool EnqueueEvent(CaptureEvent e)
    {
        if (queue.Writer.TryWrite(new(null, null, null, null, e.Utc, e))) return true;
        Drop("Diagnoseereignis wegen voller Warteschlange nicht erfasst.");
        return false;
    }

    private void Source(string state, string detail)
    {
        lock (gate)
        {
            status = status with { Hci = state };
            if (state is "unavailable" or "partial") status = status with { Issue = status.Issue ?? detail };
            if (notes.Count < 32) notes.Add(detail);
            EnqueueEvent(new(DateTimeOffset.UtcNow, "internal", "hci", state, detail, Origin: "hci-recorder"));
        }
    }

    private async Task ConsumeAsync()
    {
        await foreach (var item in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (item.Event != null) Add(item.Event);
            else if (item.Data == null) bridge.End(item.Key!, item.Utc);
            else
            {
                lock (gate)
                {
                    sawBridge = true;
                    if (!bridgeCut) status = status with { Bridge = "recording" };
                    if (origins.Count < 16) origins.Add(item.Origin!);
                }
                bridge.Data(item.Key!, item.Origin!, item.Direction!, item.Data, item.Utc);
            }
        }
    }

    private void Add(CaptureEvent e)
    {
        try { journal.Add(e); }
        catch (IOException) { Drop(journal.Issue ?? "Journal nicht vollständig."); }
    }

    public void Seal()
    {
        lock (gate)
        {
            sealedRun = true;
            sealedAt = DateTimeOffset.UtcNow;
            status = status with { State = "stopping" };
        }
    }

    public async Task<CaptureStatus> FinalizeAsync()
    {
        try
        {
            stop.Cancel();
            try { await hci.ConfigureAwait(false); }
            catch (Exception ex) { Source("partial", $"HCI-Erfassung unterbrochen ({ex.GetType().Name})."); }
            queue.Writer.TryComplete();
            await worker.ConfigureAwait(false);
            bridge.Dispose();
            if (gap != null) Add(new(gapAt, "internal", "bridge", "capture_gap", gap, Origin: "bridge-recorder"));
            if (File.Exists(hciPath))
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                try { decoder = await HciAnalyzer.AnalyzeAsync(hciPath, Add, limit.Token, localHeadUnit: true).ConfigureAwait(false); }
                catch (Exception ex) { decoder = $"HCI-Auswertung nicht vollständig ({ex.GetType().Name})."; Note(decoder); }
            }
            lock (gate)
            {
                status = status with { Bridge = bridgeCut ? "partial" : sawBridge ? "stopped" : "waiting" };
                if (!sawBridge) notes.Add("Kein Bridge-Datenstrom beobachtet; Quellfunktion nicht bestätigt.");
                foreach (string origin in origins) notes.Add("Bridge-Herkunft: " + origin);
            }
            var final = EndStatus();
            Volatile.Write(ref report, journal.Complete(final, decoder));
            if (journal.Issue != null) Note(journal.Issue);
            Manifest(sealedAt, EndStatus());
        }
        catch (Exception ex)
        {
            Note($"Abschluss der Aufnahme unvollständig ({ex.GetType().Name}).");
            Volatile.Write(ref report, $"# Teilaufnahme – Abschluss nicht bestätigt\n\n{Status.Issue}\n\n{report}");
        }
        finally
        {
            bridge.Dispose();
            journal.Dispose();
            stop.Dispose();
            lock (gate) status = EndStatus();
        }
        return Status;
    }

    private void Note(string reason)
    {
        lock (gate)
        {
            if (notes.Count < 64) notes.Add(reason);
            status = status with { Issue = status.Issue == null ? reason : $"{status.Issue} {reason}" };
        }
    }

    private CaptureStatus EndStatus()
    {
        var s = Status;
        bool complete = s.Hci == "stopped" && s.Bridge == "stopped" && s.Dropped == 0 && s.Issue == null;
        return s with { State = complete ? "complete" : "partial" };
    }

    private void Manifest(DateTimeOffset? ended, CaptureStatus? final = null) =>
        CaptureManifest.Write(final ?? Status, started, ended, decoder, maxRawBytes, maxEventBytes, adapter, notes);
}
