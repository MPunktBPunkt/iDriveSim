using System.Net.Sockets;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Transport.BlueZ;

public sealed class TcpBridgeConnection : ITransportConnection
{
    private readonly NetworkStream _stream;
    private readonly TcpClient _client;
    private bool _disposed;

    public TcpBridgeConnection(TcpClient client, TransportEndpoint local, TransportEndpoint? remote)
    {
        _client = client;
        _stream = client.GetStream();
        ConnectionId = Guid.NewGuid().ToString("N");
        Local = local;
        Remote = remote;
    }

    public string ConnectionId { get; }
    public TransportEndpoint Local { get; }
    public TransportEndpoint? Remote { get; }
    public bool IsConnected => !_disposed && _client.Connected;

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        await _stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return await _stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try { _stream.Dispose(); } catch { /* ignore */ }
        try { _client.Dispose(); } catch { /* ignore */ }
        await Task.CompletedTask;
    }
}
