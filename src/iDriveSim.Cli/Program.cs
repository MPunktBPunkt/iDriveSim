using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Hosting;
using iDriveSim.Hosting.Tracing;
using iDriveSim.Transport.BlueZ;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateLogger();

static JsonSerializerOptions JsonOpts() => new()
{
    WriteIndented = true,
    Converters = { new JsonStringEnumConverter() }
};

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
var nameArg = new Argument<string>("name", () => "bcl-handshake", "bcl-handshake | rfcomm-session | local-ui-smoke");
scenarioCmd.AddArgument(nameArg);
scenarioCmd.SetHandler(async (string name) =>
{
    var services = new ServiceCollection().AddIDriveSimCore().BuildServiceProvider();
    if (name.Equals("local-ui-smoke", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("local-ui-smoke: UI deferred; planned HTTP port=38304.");
        Environment.ExitCode = 0;
        return;
    }

    if (name.Equals("bcl-handshake", StringComparison.OrdinalIgnoreCase))
    {
        var scenario = services.GetRequiredService<BclInMemoryScenario>();
        var result = await scenario.RunAsync();
        Console.WriteLine(JsonSerializer.Serialize(result, JsonOpts()));
        Environment.ExitCode = result.BclState == iDriveSim.Bcl.BclSessionState.Active ? 0 : 1;
        return;
    }

    if (name.Equals("rfcomm-session", StringComparison.OrdinalIgnoreCase))
    {
        var scenario = services.GetRequiredService<RfcommSessionScenario>();
        var result = await scenario.RunLoopbackAsync(consoleTrace: true);
        // Don't dump full traces twice
        var slim = new
        {
            result.SessionId,
            result.FinalHuState,
            result.BclState,
            result.SessionPhase,
            result.BytesIn,
            result.BytesOut,
            result.FramesReceived,
            result.OutboundChunks,
            result.PeerHandshake,
            result.Error,
            TraceCount = result.Traces.Count
        };
        Console.WriteLine(JsonSerializer.Serialize(slim, JsonOpts()));
        Environment.ExitCode = result.BclState == iDriveSim.Bcl.BclSessionState.Active ? 0 : 1;
        return;
    }

    Console.Error.WriteLine($"Unknown scenario: {name}");
    Environment.ExitCode = 1;
}, nameArg);

var listenCmd = new Command("listen", "HU listen path: wait for BCL over loopback or BlueZ host bridge");
var transportOpt = new Option<string>("--transport", () => "loopback", "loopback | bluez");
var timeoutOpt = new Option<int>("--timeout", () => 60, "Seconds to wait for BCL Active");
var sasVerifyOpt = new Option<string>("--sas-verify", () => "accept-any",
    "SAS mode: accept-any | observe | strict");
var logDirOpt = new Option<string?>("--log-dir", () => null,
    "Write multi-file JSONL event logs under DIR/<runId>/{session,bcl,etch,sas,transport}.jsonl");
var labCapsOpt = new Option<bool>("--lab-caps", () => false,
    "Use small lab RHMI caps (~315 B) instead of Field B3 (~5306 B). Reproduces AAIdrive re-login storm.");
var cdsProfileOpt = new Option<string?>("--cds-profile", () => null,
    "CDS snapshot JSON (idrivesim-cds-profile). Default: embedded F20 idle Sport from AAIdrive screenshots.");
var strictBclOpt = new Option<bool>("--strict-bcl", () => false,
    "Reject Etch on port 4004 until peer BCL HANDSHAKE and OPEN 4004 (F20 / iDriveLab training).");
var f20SpineOpt = new Option<bool?>("--f20-music-spine", () => null,
    "B3 Music NP spine (layout seed, AV grant). Default: on unless IDRIVESIM_F20_MUSIC_SPINE=0.");
listenCmd.AddOption(transportOpt);
listenCmd.AddOption(timeoutOpt);
listenCmd.AddOption(sasVerifyOpt);
listenCmd.AddOption(logDirOpt);
listenCmd.AddOption(labCapsOpt);
listenCmd.AddOption(cdsProfileOpt);
listenCmd.AddOption(strictBclOpt);
listenCmd.AddOption(f20SpineOpt);
listenCmd.SetHandler(async (string transport, int timeout, string sasVerify, string? logDir, bool labCaps, string? cdsProfile, bool strictBcl, bool? f20MusicSpine) =>
{
    var services = new ServiceCollection().AddIDriveSimCore().BuildServiceProvider();
    var scenario = services.GetRequiredService<RfcommSessionScenario>();
    if (!TryParseSasVerify(sasVerify, out var mode))
    {
        Console.Error.WriteLine("sas-verify must be accept-any|observe|strict");
        Environment.ExitCode = 1;
        return;
    }

    var caps = labCaps ? RhmiCapabilitiesSource.LabStub : RhmiCapabilitiesSource.FieldB3;
    if (!string.IsNullOrWhiteSpace(cdsProfile))
    {
        FieldCdsProfile.OverridePath = Path.GetFullPath(cdsProfile);
    }

    SessionEventLog? eventLog = null;
    if (!string.IsNullOrWhiteSpace(logDir))
    {
        eventLog = new SessionEventLog(logDir!);
        Console.WriteLine($"event-log: {eventLog.Directory}");
    }

    try
    {
        BclSessionRunnerResult result;
        if (transport.Equals("loopback", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"listen: loopback mode (synthetic phone) sas={mode} caps={caps}");
            result = await scenario.RunLoopbackAsync(
                consoleTrace: true,
                sasVerifyMode: mode,
                eventLog: eventLog,
                capabilitiesSource: caps,
                cdsProfilePath: cdsProfile,
                requirePeerBclEtch: strictBcl,
                f20MusicSpine: f20MusicSpine);
        }
        else if (transport.Equals("bluez", StringComparison.OrdinalIgnoreCase))
        {
            var opts = new BlueZHostOptions();
            Console.WriteLine($"listen: bluez host bridge {opts.SshTarget} adapter={opts.AdapterAddress} ch={opts.RfcommChannel} tcp={opts.TcpPort} sas={mode} caps={caps}");
            Console.WriteLine("waiting for RFCOMM peer (phone or scripts/bt_host_fake_phone.py)...");
            result = await scenario.RunBlueZHostAsync(
                opts,
                TimeSpan.FromSeconds(timeout),
                consoleTrace: true,
                sasVerifyMode: mode,
                eventLog: eventLog,
                capabilitiesSource: caps,
                cdsProfilePath: cdsProfile,
                requirePeerBclEtch: strictBcl,
                f20MusicSpine: f20MusicSpine);
        }
        else
        {
            Console.Error.WriteLine("transport must be loopback|bluez");
            Environment.ExitCode = 1;
            return;
        }

        var slim = new
        {
            result.SessionId,
            result.FinalHuState,
            result.BclState,
            result.SessionPhase,
            result.BytesIn,
            result.BytesOut,
            result.FramesReceived,
            result.OutboundChunks,
            result.PeerHandshake,
            result.Error,
            TraceCount = result.Traces.Count,
            SasVerifyMode = mode.ToString(),
            CapabilitiesSource = caps.ToString(),
            EventLogDir = eventLog?.Directory,
        };
        Console.WriteLine(JsonSerializer.Serialize(slim, JsonOpts()));
        if (eventLog is not null)
        {
            Console.WriteLine($"event-log done: {eventLog.Directory}");
        }

        Environment.ExitCode = result.BclState == iDriveSim.Bcl.BclSessionState.Active && result.Error is null ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("listen failed: " + ex.Message);
        Environment.ExitCode = 1;
    }
    finally
    {
        eventLog?.Dispose();
    }
}, transportOpt, timeoutOpt, sasVerifyOpt, logDirOpt, labCapsOpt, cdsProfileOpt, strictBclOpt, f20SpineOpt);

static bool TryParseSasVerify(string raw, out SasVerifyMode mode)
{
    switch (raw.Trim().ToLowerInvariant().Replace('_', '-'))
    {
        case "accept-any":
        case "acceptany":
        case "any":
            mode = SasVerifyMode.AcceptAny;
            return true;
        case "observe":
            mode = SasVerifyMode.Observe;
            return true;
        case "strict":
            mode = SasVerifyMode.Strict;
            return true;
        default:
            mode = SasVerifyMode.AcceptAny;
            return false;
    }
}

var bluezCmd = new Command("bluez", "BlueZ host bridge management (SSH to Proxmox)");
var deployCmd = new Command("deploy", "Deploy/start RFCOMM↔TCP bridge on BlueZ host");
deployCmd.SetHandler(async () =>
{
    try
    {
        await using var controller = new BlueZHostBridgeController();
        Console.WriteLine($"Deploying to {controller.Options.SshTarget} adapter={controller.Options.AdapterAddress} ch={controller.Options.RfcommChannel} tcp={controller.Options.TcpPort}");
        await controller.DeployAsync();
        // Do not open a local SSH forward here — it would die when this process exits.
        // `listen --transport bluez` opens its own forward for the session lifetime.
        Console.WriteLine("bridge: deployed on host (systemd idrivesim-rfcomm-bridge)");
        Console.WriteLine($"host path: 127.0.0.1:{controller.Options.TcpPort} (HU) + :{controller.Options.PhoneTcpPort} (lab phone)");
        Console.WriteLine("next: idrivesim listen --transport bluez");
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
    Console.WriteLine("RFCOMM bridge TCP: 38306");
});

var exportActionMapCmd = new Command("export-action-map", "Export HuActionMap JSON from embedded music DESCRIPTION");
exportActionMapCmd.SetHandler(() =>
{
    var rows = MusicRhmiSpine.Actions.ExportRows();
    var json = JsonSerializer.Serialize(rows, JsonOpts());
    Console.WriteLine(json);
});

root.AddCommand(doctorCmd);
root.AddCommand(scenarioCmd);
root.AddCommand(listenCmd);
root.AddCommand(bluezCmd);
root.AddCommand(versionCmd);
root.AddCommand(exportActionMapCmd);

return await root.InvokeAsync(args);
