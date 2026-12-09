using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Hosting.Capture;

/// <summary>Observes completed transport operations, without owning or starting a capture run.</summary>
internal sealed class CaptureTap(ITransportConnection inner, BluetoothCapture capture, Func<string> origin)
    : ITransportConnection
{
    private readonly SemaphoreSlim _read = new(1), _write = new(1);
    private readonly object _disposeGate = new(), _observationGate = new();
    private Task? _disposeTask;
    private volatile bool _closing;
    private bool _observationFailed, _readEnded;

    public string ConnectionId { get; } = Guid.NewGuid().ToString("N");
    public TransportEndpoint Local => inner.Local;
    public TransportEndpoint? Remote => inner.Remote;
    public bool IsConnected => inner.IsConnected;

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _read.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            int n = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (n > 0) Record(CaptureBridgeWriter.Inbound, buffer[..n]);
            else if (!buffer.IsEmpty && !_readEnded && !_closing)
            {
                _readEnded = true;
                // A zero-byte TCP read is observable now; it is not an HCI disconnect
                // and it does not prevent writing to a half-closed socket.
                try { capture.Observe(new(DateTimeOffset.UtcNow, "internal", "bridge", "bridge_read_eof",
                    "TCP-Leseseite beendet", ConnectionId, Origin: "bridge-transport/" + origin())); }
                catch (Exception) { /* Observability only. */ }
            }
            return n;
        }
        finally { _read.Release(); }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            await inner.WriteAsync(data, cancellationToken).ConfigureAwait(false);
            if (!data.IsEmpty) Record(CaptureBridgeWriter.Outbound, data);
        }
        finally { _write.Release(); }
    }

    private void Record(string direction, ReadOnlyMemory<byte> data)
    {
        lock (_observationGate)
        {
            if (_observationFailed) return;
            try { capture.Bytes(ConnectionId, origin(), direction, data); }
            catch (Exception)
            {
                _observationFailed = true; // Never resume behind an unaccounted-for chunk.
                try { capture.Observe(new(DateTimeOffset.UtcNow, "internal", "bridge", "capture_gap",
                    "Bridge-Tap konnte die Beobachtung nicht übergeben.", ConnectionId)); }
                catch (Exception) { /* Observability only. */ }
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeGate)
        {
            _closing = true;
            return new(_disposeTask ??= CloseAsync());
        }
    }

    private async Task CloseAsync()
    {
        // Closing the actual socket unblocks a pending read. Do not send End ahead of an
        // operation which has already succeeded but has not yet reported its bytes.
        try { await inner.DisposeAsync().ConfigureAwait(false); }
        finally
        {
            await _read.WaitAsync().ConfigureAwait(false);
            await _write.WaitAsync().ConfigureAwait(false);
            try { capture.End(ConnectionId); }
            catch (Exception) { /* A capture failure is not a transport failure. */ }
            finally { _write.Release(); _read.Release(); }
        }
    }
}
