using System.Threading.Channels;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Transport.InMemory;

/// <summary>Paired in-process duplex byte pipes for deterministic BCL/session tests.</summary>
public sealed class InMemoryTransportConnection : ITransportConnection
{
    private readonly Channel<byte[]> _inbound;
    private readonly Channel<byte[]> _outbound;
    private readonly CancellationTokenSource _cts = new();
    private byte[] _pending = Array.Empty<byte>();
    private int _pendingOffset;
    private bool _disposed;

    internal InMemoryTransportConnection(
        string connectionId,
        TransportEndpoint local,
        TransportEndpoint? remote,
        Channel<byte[]> inbound,
        Channel<byte[]> outbound)
    {
        ConnectionId = connectionId;
        Local = local;
        Remote = remote;
        _inbound = inbound;
        _outbound = outbound;
    }

    public string ConnectionId { get; }
    public TransportEndpoint Local { get; }
    public TransportEndpoint? Remote { get; }
    public bool IsConnected => !_disposed && !_cts.IsCancellationRequested;

    public static (InMemoryTransportConnection A, InMemoryTransportConnection B) CreatePair(
        string? id = null)
    {
        var connectionId = id ?? Guid.NewGuid().ToString("N");
        var aToB = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var bToA = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var epA = new TransportEndpoint(TransportKind.InMemory, "inmemory-a");
        var epB = new TransportEndpoint(TransportKind.InMemory, "inmemory-b");
        var a = new InMemoryTransportConnection(connectionId + "-a", epA, epB, bToA, aToB);
        var b = new InMemoryTransportConnection(connectionId + "-b", epB, epA, aToB, bToA);
        return (a, b);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (data.IsEmpty)
        {
            return ValueTask.CompletedTask;
        }

        var copy = data.ToArray();
        if (!_outbound.Writer.TryWrite(copy))
        {
            throw new InvalidOperationException("in-memory outbound channel closed");
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (buffer.Length == 0)
        {
            return 0;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cts.Token);

        while (_pendingOffset >= _pending.Length)
        {
            if (!await _inbound.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false))
            {
                return 0;
            }

            if (!_inbound.Reader.TryRead(out var chunk) || chunk.Length == 0)
            {
                continue;
            }

            _pending = chunk;
            _pendingOffset = 0;
        }

        var available = _pending.Length - _pendingOffset;
        var toCopy = Math.Min(available, buffer.Length);
        _pending.AsSpan(_pendingOffset, toCopy).CopyTo(buffer.Span);
        _pendingOffset += toCopy;
        return toCopy;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _outbound.Writer.TryComplete();
        _inbound.Writer.TryComplete();
        _cts.Dispose();
        await Task.CompletedTask;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

public sealed class InMemoryTransportListener : ITransportListener
{
    private readonly Channel<ITransportConnection> _accepts =
        Channel.CreateUnbounded<ITransportConnection>();
    private bool _listening;

    public InMemoryTransportListener(TransportEndpoint? endpoint = null)
    {
        Endpoint = endpoint ?? new TransportEndpoint(TransportKind.InMemory, "inmemory-listener");
    }

    public TransportEndpoint Endpoint { get; }
    public bool IsListening => _listening;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        _listening = true;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _listening = false;
        _accepts.Writer.TryComplete();
        return Task.CompletedTask;
    }

    /// <summary>Inject a pre-paired peer connection for AcceptAsync.</summary>
    public void EnqueueAccepted(ITransportConnection connection)
    {
        if (!_accepts.Writer.TryWrite(connection))
        {
            throw new InvalidOperationException("listener accept queue closed");
        }
    }

    public async Task<ITransportConnection> AcceptAsync(CancellationToken cancellationToken = default)
    {
        if (!_listening)
        {
            throw new InvalidOperationException("listener not started");
        }

        return await _accepts.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}

public sealed class InMemoryTransportFactory : ITransportFactory
{
    public TransportKind Kind => TransportKind.InMemory;

    public ITransportListener CreateListener(TransportEndpoint endpoint) =>
        new InMemoryTransportListener(endpoint);

    public Task<ITransportConnection> ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        // Connect creates a pair and returns the "client" side; peer must be accepted separately in tests.
        var (client, server) = InMemoryTransportConnection.CreatePair();
        // stash server on endpoint name convention — tests should prefer CreatePair directly
        _ = server;
        return Task.FromResult<ITransportConnection>(client);
    }
}
