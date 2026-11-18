using System.Text.Json;
using iDriveSim.Core.Evidence;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Transport.Replay;

public sealed record ReplayPacket(
    double OffsetMs,
    string Direction,
    string Hex);

public sealed class ReplayScript
{
    public string Name { get; init; } = "unnamed";
    public EvidenceMetadata? Evidence { get; init; }
    public List<ReplayPacket> Packets { get; init; } = new();

    public static ReplayScript FromJson(string json) =>
        JsonSerializer.Deserialize<ReplayScript>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new ReplayScript();

    public static ReplayScript LoadFile(string path) => FromJson(File.ReadAllText(path));
}

/// <summary>
/// Read-only replay of captured/sanitized byte bursts as a transport connection (inbound only).
/// Writes are accepted and discarded (logged by caller).
/// </summary>
public sealed class ReplayTransportConnection : ITransportConnection
{
    private readonly Queue<byte[]> _inbound;
    private byte[] _pending = Array.Empty<byte>();
    private int _pendingOffset;
    private bool _disposed;

    public ReplayTransportConnection(ReplayScript script, string? connectionId = null)
    {
        Script = script;
        ConnectionId = connectionId ?? Guid.NewGuid().ToString("N");
        Local = new TransportEndpoint(TransportKind.Replay, "replay:" + script.Name);
        _inbound = new Queue<byte[]>(
            script.Packets
                .Where(p => p.Direction.Equals("in", StringComparison.OrdinalIgnoreCase)
                            || p.Direction.Equals("rx", StringComparison.OrdinalIgnoreCase)
                            || p.Direction.Equals("to-hu", StringComparison.OrdinalIgnoreCase))
                .Select(p => Convert.FromHexString(p.Hex.Replace(" ", ""))));
    }

    public ReplayScript Script { get; }
    public string ConnectionId { get; }
    public TransportEndpoint Local { get; }
    public TransportEndpoint? Remote => null;
    public bool IsConnected => !_disposed;

    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        // Replay is inbound-driven; outbound discarded for MVP.
        return ValueTask.CompletedTask;
    }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.Length == 0)
        {
            return ValueTask.FromResult(0);
        }

        while (_pendingOffset >= _pending.Length)
        {
            if (_inbound.Count == 0)
            {
                return ValueTask.FromResult(0);
            }

            _pending = _inbound.Dequeue();
            _pendingOffset = 0;
        }

        var available = _pending.Length - _pendingOffset;
        var toCopy = Math.Min(available, buffer.Length);
        _pending.AsSpan(_pendingOffset, toCopy).CopyTo(buffer.Span);
        _pendingOffset += toCopy;
        return ValueTask.FromResult(toCopy);
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class ReplayTransportFactory : ITransportFactory
{
    public TransportKind Kind => TransportKind.Replay;

    public ITransportListener CreateListener(TransportEndpoint endpoint) =>
        throw new NotSupportedException("Replay transport is connection-only in MVP");

    public Task<ITransportConnection> ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint.Address) || !File.Exists(endpoint.Address))
        {
            throw new FileNotFoundException("Replay script path required in endpoint.Address", endpoint.Address);
        }

        var script = ReplayScript.LoadFile(endpoint.Address);
        return Task.FromResult<ITransportConnection>(new ReplayTransportConnection(script));
    }
}
