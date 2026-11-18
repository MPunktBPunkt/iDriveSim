using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateLogger();

var root = new RootCommand("iDriveSim — evidence-driven experimental BMW HU simulator");

var doctorCmd = new Command("doctor", "Probe host USB/Bluetooth/.NET readiness");
doctorCmd.SetHandler(async () =>
{
    var services = new ServiceCollection().AddIDriveSimCore().BuildServiceProvider();
    var doctor = services.GetRequiredService<EnvironmentDoctor>();
    var report = await doctor.RunAsync();
    foreach (var f in report.Findings)
    {
        var tag = f.Severity.ToString().ToUpperInvariant();
        Console.WriteLine($"[{tag}] {f.Code}: {f.Title} — {f.Detail}");
        if (!string.IsNullOrWhiteSpace(f.Remediation))
        {
            Console.WriteLine($"         fix: {f.Remediation}");
        }
    }

    Console.WriteLine(report.IsHealthy
        ? "doctor: OK (warnings may remain)"
        : "doctor: issues detected");
    Environment.ExitCode = report.Findings.Any(x => x.Severity == DoctorSeverity.Error) ? 2 : 0;
});

var scenarioCmd = new Command("scenario", "Run a named MVP scenario");
var nameArg = new Argument<string>("name", () => "bcl-handshake", "Scenario name (bcl-handshake)");
scenarioCmd.AddArgument(nameArg);
scenarioCmd.SetHandler(async (string name) =>
{
    if (!name.Equals("bcl-handshake", StringComparison.OrdinalIgnoreCase)
        && !name.Equals("local-ui-smoke", StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine($"Unknown scenario: {name}");
        Environment.ExitCode = 1;
        return;
    }

    if (name.Equals("local-ui-smoke", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("local-ui-smoke: UI deferred; use doctor + bcl-handshake for now. Planned HTTP port=38304.");
        Environment.ExitCode = 0;
        return;
    }

    var services = new ServiceCollection().AddIDriveSimCore().BuildServiceProvider();
    var scenario = services.GetRequiredService<BclInMemoryScenario>();
    var result = await scenario.RunAsync();
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } }));
    Environment.ExitCode = result.BclState == iDriveSim.Bcl.BclSessionState.Active ? 0 : 1;
}, nameArg);

var versionCmd = new Command("version", "Print version");
versionCmd.SetHandler(() =>
{
    Console.WriteLine("iDriveSim 0.1.0-mvp (net8.0)");
    Console.WriteLine("UI port (planned): 38304");
});

root.AddCommand(doctorCmd);
root.AddCommand(scenarioCmd);
root.AddCommand(versionCmd);

return await root.InvokeAsync(args);
