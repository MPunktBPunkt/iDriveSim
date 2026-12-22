using iDriveSim.Core.Runtime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iDriveSim.Hosting;

public sealed class TcpEtchTunnelHostedService : IHostedService
{
    private readonly ILogger<TcpEtchTunnelHostedService> _log;
    private readonly IServiceProvider? _services;
    private TcpEtchTunnelHost? _host;

    public TcpEtchTunnelHostedService(
        ILogger<TcpEtchTunnelHostedService>? logger = null,
        IServiceProvider? services = null)
    {
        _log = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TcpEtchTunnelHostedService>.Instance;
        _services = services;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!TcpEtchTunnelOptions.Enabled)
        {
            return;
        }

        // Pfad B (adb reverse / localhost Etch) must always project AM/RHMI into the preview,
        // even when Real-BT lab listen is enabled for RFCOMM captures.
        var project = true;
        _host = new TcpEtchTunnelHost(
            _log,
            project ? _services?.GetService(typeof(HuRuntime)) as HuRuntime : null,
            project ? _services?.GetService(typeof(TunnelPhoneControl)) as TunnelPhoneControl : null);
        try
        {
            await _host.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "TCP Etch tunnel failed to start");
            await _host.DisposeAsync().ConfigureAwait(false);
            _host = null;
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_host is null)
        {
            return;
        }

        await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }
}
