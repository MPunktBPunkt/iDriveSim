using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iDriveSim.Hosting;

public sealed class TcpEtchTunnelHostedService : IHostedService
{
    private readonly ILogger<TcpEtchTunnelHostedService> _log;
    private TcpEtchTunnelHost? _host;

    public TcpEtchTunnelHostedService(ILogger<TcpEtchTunnelHostedService>? logger = null) =>
        _log = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TcpEtchTunnelHostedService>.Instance;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!TcpEtchTunnelOptions.Enabled)
        {
            return;
        }

        _host = new TcpEtchTunnelHost(_log);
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