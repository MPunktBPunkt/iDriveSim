using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>Listens on loopback for raw Etch (myBMW tunnel path). Parallel to RFCOMM/BCL.</summary>
public sealed class TcpEtchTunnelHost : IAsyncDisposable
{
    private readonly ILogger _log;
    private readonly List<TcpListener> _listeners = [];
    private readonly List<Task> _acceptTasks = [];
    private CancellationTokenSource? _cts;

    public TcpEtchTunnelHost(ILogger? logger = null) =>
        _log = logger ?? NullLogger.Instance;

    public IReadOnlyList<int> BoundPorts { get; private set; } = [];

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var host = TcpEtchTunnelOptions.BindHost;
        var phoneSrc = TcpEtchTunnelOptions.PhoneSrc;
        var ports = new List<int>();

        foreach (var port in TcpEtchTunnelOptions.ListenPorts.Distinct().Order())
        {
            var listener = new TcpListener(IPAddress.Parse(host), port);
            try
            {
                listener.Start();
                _listeners.Add(listener);
                ports.Add(port);
                var localPort = port;
                _acceptTasks.Add(AcceptLoopAsync(listener, phoneSrc, localPort, _cts.Token));
            }
            catch (SocketException ex)
            {
                _log.LogWarning(ex, "TCP Etch tunnel could not bind {Host}:{Port}", host, port);
            }
        }

        BoundPorts = ports;
        if (ports.Count == 0)
        {
            throw new InvalidOperationException(
                $"TCP Etch tunnel: no ports bound on {host} (check {TcpEtchTunnelOptions.PortsEnv})");
        }

        _log.LogInformation(
            "TCP Etch tunnel listening on {Host} ports [{Ports}] phoneSrc={Src} (adb reverse for phone tests)",
            host,
            string.Join(", ", ports),
            phoneSrc);
        await Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(TcpListener listener, ushort phoneSrc, int port, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex) when (token.IsCancellationRequested)
            {
                _log.LogDebug(ex, "TCP Etch accept cancelled on port {Port}", port);
                break;
            }

            if (client is null)
            {
                continue;
            }

            var remote = client.Client.RemoteEndPoint?.ToString() ?? "?";
            _log.LogInformation("TCP Etch tunnel client connected port={Port} remote={Remote}", port, remote);
            _ = Task.Run(async () =>
            {
                try
                {
                    using (client)
                    {
                        await TcpEtchTunnelConnection.RunAsync(
                            client,
                            phoneSrc,
                            logger: _log,
                            cancellationToken: token).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "TCP Etch tunnel client handler failed port={Port}", port);
                }
            }, CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);
        foreach (var listener in _listeners)
        {
            try
            {
                listener.Stop();
            }
            catch (Exception)
            {
                // ignore
            }
        }

        try
        {
            await Task.WhenAll(_acceptTasks).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // ignore on shutdown
        }

        _cts.Dispose();
        _cts = null;
        _listeners.Clear();
        _acceptTasks.Clear();
    }
}