namespace iDriveSim.Transport.Abstractions;

public enum TransportKind
{
    InMemory,
    Replay,
    BlueZRfcomm
}

public sealed record TransportEndpoint(
    TransportKind Kind,
    string Name,
    string? Address = null,
    int? Channel = null);

public sealed class TransportBytes
{
    public required byte[] Data { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public interface ITransportConnection : IAsyncDisposable
{
    string ConnectionId { get; }
    TransportEndpoint Local { get; }
    TransportEndpoint? Remote { get; }
    bool IsConnected { get; }

    ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default);
}

public interface ITransportListener : IAsyncDisposable
{
    TransportEndpoint Endpoint { get; }
    bool IsListening { get; }

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task<ITransportConnection> AcceptAsync(CancellationToken cancellationToken = default);
}

public interface ITransportFactory
{
    TransportKind Kind { get; }
    ITransportListener CreateListener(TransportEndpoint endpoint);
    Task<ITransportConnection> ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default);
}
