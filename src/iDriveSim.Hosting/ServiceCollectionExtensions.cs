using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Features;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Session;
using iDriveSim.Core.State;
using iDriveSim.Core.Time;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;
using iDriveSim.Transport.InMemory;
using iDriveSim.Transport.Replay;
using Microsoft.Extensions.DependencyInjection;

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
        services.AddSingleton<BclInMemoryScenario>();
        services.AddSingleton<BclSessionRunner>();
        services.AddSingleton<RfcommSessionScenario>();
        services.AddSingleton<ITransportFactory, InMemoryTransportFactory>();
        services.AddSingleton<ReplayTransportFactory>();
        services.AddSingleton<BlueZTransportFactory>();
        services.AddSingleton<ITransportDoctor, BlueZTransportDoctor>();
        services.AddHuRuntime();
        return services;
    }

    /// <summary>
    /// Lab HU UI runtime: one process-wide instance (not multi-session). Distinct from <see cref="HuStateMachine"/>.
    /// </summary>
    public static IServiceCollection AddHuRuntime(this IServiceCollection services)
    {
        services.AddSingleton<DiagnosticEventCollector>();
        services.AddSingleton<IDiagnosticEventSink>(sp => sp.GetRequiredService<DiagnosticEventCollector>());
        services.AddSingleton<HuRuntime>(sp =>
        {
            var collector = sp.GetRequiredService<DiagnosticEventCollector>();
            return new HuRuntime(
                sp.GetRequiredService<IClock>(),
                collector,
                () => collector.NextId());
        });
        return services;
    }
}
