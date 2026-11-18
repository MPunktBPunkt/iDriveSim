using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Hosting;
using iDriveSim.Transport.BlueZ;
using Microsoft.Extensions.DependencyInjection;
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

var bluezCmd = new Command("bluez", "BlueZ host bridge management (SSH to Proxmox)");
var deployCmd = new Command("deploy", "Deploy/start RFCOMM↔TCP bridge on BlueZ host");
deployCmd.SetHandler(async () =>
{
    try
    {
        await using var controller = new BlueZHostBridgeController();
        Console.WriteLine($"Deploying to {controller.Options.SshTarget} adapter={controller.Options.AdapterAddress} ch={controller.Options.RfcommChannel} tcp={controller.Options.TcpPort}");
        await controller.DeployAsync();
        await controller.EnsureForwardAsync();
        Console.WriteLine("bridge: deployed + local SSH forward up");
        Console.WriteLine($"connect path: 127.0.0.1:{controller.Options.TcpPort} → host RFCOMM");
        Environment.ExitCode = 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"bluez deploy failed: {ex.Message}");
        Environment.ExitCode = 1;
    }
});

var statusCmd = new Command("status", "Show BlueZ host / bridge status");
statusCmd.SetHandler(async () =>
{
    var report = new DoctorReport();
    await using var controller = new BlueZHostBridgeController();
    var native = NativeBluetoothProbe.IsAfBluetoothAvailable(out var detail);
    Console.WriteLine($"native AF_BLUETOOTH: {(native ? "yes" : "no")} — {detail}");
    await controller.ProbeAsync(report);
    foreach (var f in report.Findings)
    {
        Console.WriteLine($"[{f.Severity}] {f.Code}: {f.Detail}");
    }
});

bluezCmd.AddCommand(deployCmd);
bluezCmd.AddCommand(statusCmd);

var versionCmd = new Command("version", "Print version");
versionCmd.SetHandler(() =>
{
    Console.WriteLine("iDriveSim 0.1.0-mvp (net8.0)");
    Console.WriteLine("UI port (planned): 38304");
    Console.WriteLine("RFCOMM bridge TCP (planned): 38306");
});

root.AddCommand(doctorCmd);
root.AddCommand(scenarioCmd);
root.AddCommand(bluezCmd);
root.AddCommand(versionCmd);

return await root.InvokeAsync(args);
