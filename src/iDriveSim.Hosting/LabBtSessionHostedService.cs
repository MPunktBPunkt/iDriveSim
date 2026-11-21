using Microsoft.Extensions.Hosting;

namespace iDriveSim.Hosting;

/// <summary>Owns <see cref="LabBtSessionCoordinator"/> lifetime when real BT is enabled.</summary>
public sealed class LabBtSessionHostedService : IHostedService
{
    private readonly LabBtSessionCoordinator _coordinator;

    public LabBtSessionHostedService(LabBtSessionCoordinator coordinator)
    {
        _coordinator = coordinator;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken) =>
        await _coordinator.DisposeAsync().ConfigureAwait(false);
}
