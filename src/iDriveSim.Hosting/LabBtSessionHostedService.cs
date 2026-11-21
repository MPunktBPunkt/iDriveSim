using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iDriveSim.Hosting;

/// <summary>Owns <see cref="LabBtSessionCoordinator"/> lifetime when real BT is enabled.</summary>
public sealed class LabBtSessionHostedService : IHostedService
{
    private readonly LabBtSessionCoordinator _coordinator;
    private readonly ILogger<LabBtSessionHostedService> _log;

    public LabBtSessionHostedService(
        LabBtSessionCoordinator coordinator,
        ILogger<LabBtSessionHostedService>? logger = null)
    {
        _coordinator = coordinator;
        _log = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<LabBtSessionHostedService>.Instance;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_coordinator.IsEnabled)
        {
            return Task.CompletedTask;
        }

        // Arm RFCOMM/BCL listen immediately so phone can go green without waiting for UI Press.
        _ = Task.Run(async () =>
        {
            try
            {
                await _coordinator.EnsureListeningAsync(CancellationToken.None).ConfigureAwait(false);
                _log.LogInformation("Real BT BCL listen armed at startup");
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Real BT BCL listen arm at startup failed");
            }
        }, CancellationToken.None);

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken) =>
        await _coordinator.DisposeAsync().ConfigureAwait(false);
}
