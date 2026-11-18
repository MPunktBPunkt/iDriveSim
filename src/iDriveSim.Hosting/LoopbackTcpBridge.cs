using System.Net;
using System.Net.Sockets;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting;

/// <summary>
/// Local stand-in for the host RFCOMM↔TCP bridge: HU connects to port A, phone to port B, bytes are piped.
/// </summary>
public sealed class LoopbackTcpBridge : IAsyncDisposable
{
    private readonly TcpListener _huListener;
    private readonly TcpListener _phoneListener;
    private readonly CancellationTokenSource _cts = new();
    private Task? _pipeTask;
    private bool _disposed;

    public LoopbackTcpBridge(IPAddress? address = null)
    {
        var addr = address ?? IPAddress.Loopback;
        _huListener = new TcpListener(addr, 0);
        _phoneListener = new TcpListener(addr, 0);
    }

    public int HuPort { get; private set; }
    public int PhonePort { get; private set; }

    public void Start()
    {
        _huListener.Start();
        _phoneListener.Start();
        HuPort = ((IPEndPoint)_huListener.LocalEndpoint).Port;
        PhonePort = ((IPEndPoint)_phoneListener.LocalEndpoint).Port;
        _pipeTask = Task.Run(AcceptAndPipeAsync);
    }

    public async Task<ITransportConnection> AcceptHuConnectionAsync(CancellationToken cancellationToken = default)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, HuPort, cancellationToken).ConfigureAwait(false);
        return new TcpBridgeConnection(
            client,
            new TransportEndpoint(TransportKind.InMemory, "loopback-hu", "127.0.0.1", HuPort),
            new TransportEndpoint(TransportKind.InMemory, "loopback-phone", "127.0.0.1", PhonePort));
    }

    public async Task<TcpClient> AcceptPhoneClientAsync(CancellationToken cancellationToken = default)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, PhonePort, cancellationToken).ConfigureAwait(false);
        return client;
    }

    private async Task AcceptAndPipeAsync()
    {
        var linked = _cts.Token;
        var huTask = _huListener.AcceptTcpClientAsync(linked);
        var phoneTask = _phoneListener.AcceptTcpClientAsync(linked);
        using var hu = await huTask.ConfigureAwait(false);
        using var phone = await phoneTask.ConfigureAwait(false);
        var a = hu.GetStream();
        var b = phone.GetStream();
        var t1 = a.CopyToAsync(b, linked);
        var t2 = b.CopyToAsync(a, linked);
        try
        {
            await Task.WhenAny(t1, t2).ConfigureAwait(false);
        }
        catch
        {
            // shutdown
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        try { _huListener.Stop(); } catch { /* ignore */ }
        try { _phoneListener.Stop(); } catch { /* ignore */ }
        if (_pipeTask is not null)
        {
            try { await _pipeTask.ConfigureAwait(false); } catch { /* ignore */ }
        }

        _cts.Dispose();
    }
}
