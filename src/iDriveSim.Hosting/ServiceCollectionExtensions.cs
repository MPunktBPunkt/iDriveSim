using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Features;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Session;
using iDriveSim.Core.State;
using iDriveSim.Core.Time;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;
using iDriveSim.Transport.InMemory;
using iDriveSim.Hosting.Capture;
using iDriveSim.Transport.Replay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace iDriveSim.Hosting;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIDriveSimCore(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<HuStateMachine>();
        services.AddSingleton<SessionManager>();
        services.AddSingleton<ExperimentalFeatureRegistry>();
        services.AddSingleton<EnvironmentDoctor>();
        services.AddSingleton<CdsLabHub>();
        services.AddSingleton<BclInMemoryScenario>();
        services.AddSingleton<BclSessionRunner>();
        services.AddSingleton<RfcommSessionScenario>();
        services.AddSingleton<ITransportFactory, InMemoryTransportFactory>();
        services.AddSingleton<ReplayTransportFactory>();
        services.AddSingleton<BlueZTransportFactory>();
        services.AddSingleton<ITransportDoctor, BlueZTransportDoctor>();
        services.AddHuRuntime();
        services.AddHostedService<TcpEtchTunnelHostedService>();
        return services;
    }

    /// <summary>
    /// Lab HU UI runtime: one process-wide instance (not multi-session). Distinct from <see cref="HuStateMachine"/>.
    /// When <see cref="LabBtOptions.IsRealBtEnabled"/> and a backend is registered, pairing uses real BlueZ.
    /// </summary>
    public static IServiceCollection AddHuRuntime(this IServiceCollection services)
    {
        services.AddSingleton<DiagnosticEventCollector>();
        services.TryAddSingleton<TunnelPhoneControl>(sp => new TunnelPhoneControl(sp.GetService<CdsLabHub>()));
        services.TryAddSingleton<IDiagnosticEventSink>(sp =>
        {
            var collector = sp.GetRequiredService<DiagnosticEventCollector>();
            var capture = sp.GetService<BluetoothCapture>();
            return capture is null
                ? collector
                : new CaptureDiagnosticSink(collector, capture);
        });
        services.AddSingleton<HuRuntime>(sp =>
        {
            var collector = sp.GetRequiredService<DiagnosticEventCollector>();
            IBluetoothPairingBackend? backend = null;
            if (LabBtOptions.IsRealBtEnabled)
            {
                backend = sp.GetService<IBluetoothPairingBackend>();
            }

            // TCP-Etch (Pfad B) owns HU→phone AM/RHMI events when enabled; Real-BT keeps RFCOMM pairing.
            IPhoneAvControl? phoneAv = null;
            if (TcpEtchTunnelOptions.Enabled)
            {
                phoneAv = sp.GetRequiredService<TunnelPhoneControl>();
            }
            else if (LabBtOptions.IsRealBtEnabled)
            {
                phoneAv = sp.GetService<IPhoneAvControl>();
            }

            return new HuRuntime(
                sp.GetRequiredService<IClock>(),
                sp.GetRequiredService<IDiagnosticEventSink>(),
                () => collector.NextId(),
                pairingBackend: backend,
                phoneAv: phoneAv);
        });
        return services;
    }

    /// <summary>
    /// Registers real BlueZ pairing coordinator (gate with <c>IDRIVESIM_REAL_BT=1</c>).
    /// </summary>
    public static IServiceCollection AddLabRealBt(this IServiceCollection services)
    {
        services.AddSingleton<LabPeerCatalog>();
        services.AddSingleton<LabBtSessionCoordinator>();
        services.AddSingleton<IBluetoothPairingBackend>(sp =>
            sp.GetRequiredService<LabBtSessionCoordinator>());
        services.AddSingleton<IPhoneAvControl>(sp =>
            sp.GetRequiredService<LabBtSessionCoordinator>());
        services.AddHostedService<LabBtSessionHostedService>();
        return services;
    }
}
