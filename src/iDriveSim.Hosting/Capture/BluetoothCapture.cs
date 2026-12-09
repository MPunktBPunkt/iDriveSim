using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting.Capture;

/// <summary>One manually controlled run per host. Observers never start or stop a transport.</summary>
public sealed class BluetoothCapture : IDisposable
{
    private readonly object lifecycle = new();
    private readonly string root;
    private readonly string? webRoot;
    private readonly bool realBluetooth;
    private readonly long maxRawBytes, maxEventBytes;
    private CaptureRun? active, latest;
    private Task<CaptureStatus>? stopping;
    private CaptureStatus inactive = new(null, "idle", "waiting", "waiting", null, 0, null);
    private bool disposed;

    private static string DefaultRoot => Environment.GetEnvironmentVariable("IDRIVESIM_CAPTURE_DIR")
        ?? Path.Combine(Environment.CurrentDirectory, ".lab-logs", "bluetooth");
    public BluetoothCapture() : this(DefaultRoot, LabBtOptions.IsRealBtEnabled) { }
    public static BluetoothCapture ForWebRoot(string? webRoot) => new(DefaultRoot, LabBtOptions.IsRealBtEnabled, webRoot: webRoot);

    public BluetoothCapture(string root, bool realBluetooth, long maxRawBytes = 128L << 20, long maxEventBytes = 64L << 20, string? webRoot = null)
    {
        this.root = root;
        this.webRoot = webRoot;
        this.realBluetooth = realBluetooth;
        this.maxRawBytes = maxRawBytes;
        this.maxEventBytes = maxEventBytes;
    }

    public CaptureStatus Status { get { lock (lifecycle) return latest?.Status ?? inactive; } }
    public IReadOnlyList<CaptureEvent> Recent() { lock (lifecycle) return latest?.Recent() ?? []; }
    public string? Report() { lock (lifecycle) return latest?.Report; }

    public Task<CaptureStatus> StartAsync()
    {
        lock (lifecycle)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (active != null || stopping is { IsCompleted: false }) return Task.FromResult(Status);
            var id = Guid.NewGuid().ToString("N");
            string? directory = null;
            latest = null;
            stopping = null;
            try
            {
                directory = Path.Combine(Path.GetFullPath(root), id);
                var staticRoot = webRoot == null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(webRoot));
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                for (var p = new DirectoryInfo(directory); p != null; p = p.Parent)
                    if (p.FullName.Equals(staticRoot, comparison) || p.Name.Equals("wwwroot", StringComparison.OrdinalIgnoreCase) ||
                        (p.Exists && p.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                        throw new IOException("Kein Aufnahmeziel unter wwwroot oder über eine Verknüpfung.");
                if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
                else Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                Directory.CreateDirectory(Path.Combine(directory, "raw"));
                latest = new CaptureRun(id, directory, realBluetooth, new BlueZHostOptions(), maxRawBytes, maxEventBytes);
                Volatile.Write(ref active, latest);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                inactive = new(id, "partial", "unavailable", "unavailable", directory, 0,
                    $"Aufnahme konnte nicht angelegt werden ({ex.GetType().Name}). Ziel und Schreibrechte prüfen.");
            }
            return Task.FromResult(Status);
        }
    }

    public Task<CaptureStatus> StopAsync()
    {
        lock (lifecycle)
        {
            if (stopping != null) return stopping;
            var run = Interlocked.Exchange(ref active, null);
            if (run == null) return Task.FromResult(Status);
            run.Seal();
            return stopping = Task.Run(run.FinalizeAsync);
        }
    }

    public bool Mark(string label) => !string.IsNullOrWhiteSpace(label) && label.Length <= 80 &&
        !label.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029') &&
        (Volatile.Read(ref active)?.Offer(new(DateTimeOffset.UtcNow, "internal", "marker", "marker", label, Origin: "operator")) ?? false);

    public ITransportConnection Tap(ITransportConnection inner, string origin) => new CaptureTap(inner, this, () => origin);
    internal void Bytes(string key, string origin, string direction, ReadOnlyMemory<byte> data) =>
        Volatile.Read(ref active)?.Bytes(key, origin, direction, data);
    internal void End(string key) => Volatile.Read(ref active)?.End(key);
    internal void Observe(CaptureEvent e) => Volatile.Read(ref active)?.Offer(e);

    public void Dispose()
    {
        lock (lifecycle) disposed = true;
        StopAsync().GetAwaiter().GetResult();
    }
}
