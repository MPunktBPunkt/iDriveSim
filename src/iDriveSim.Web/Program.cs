using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using iDriveSim.Hosting.Capture;
using iDriveSim.Web.Api;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(sp =>
    BluetoothCapture.ForWebRoot(sp.GetRequiredService<IWebHostEnvironment>().WebRootPath));
builder.Services.AddIDriveSimCore();
if (LabBtOptions.IsRealBtEnabled)
{
    builder.Services.AddLabRealBt();
}

builder.Services.Configure<SimulatorOptions>(o =>
{
    o.HttpPort = 38304;
    var webUi = Environment.GetEnvironmentVariable("IDRIVESIM_ENABLE_WEB_UI");
    o.EnableWebUi = webUi is null or "" or "1" or "true" or "yes";
    o.CdsProfilePath = builder.Configuration["CdsProfile"]
        ?? Environment.GetEnvironmentVariable("IDRIVESIM_CDS_PROFILE");
    if (!string.IsNullOrWhiteSpace(o.CdsProfilePath))
    {
        FieldCdsProfile.OverridePath = o.CdsProfilePath;
    }
});

var port = builder.Configuration.GetValue("urls", (string?)null)
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS")
    ?? "http://0.0.0.0:38304";
builder.WebHost.UseUrls(port.Contains("://") ? port : $"http://0.0.0.0:{port}");

var app = builder.Build();
var enableWebUi = app.Services.GetRequiredService<IOptions<SimulatorOptions>>().Value.EnableWebUi;

if (enableWebUi)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
else
{
    app.MapGet("/", () => Results.Text(
        "iDriveSim API — set SimulatorOptions.EnableWebUi=true for HU preview. Port 38304.\n",
        "text/plain"));
}

app.MapGet("/health", (IOptions<SimulatorOptions> options) => Results.Json(new
{
    status = "ok",
    product = "iDriveSim",
    ui = options.Value.EnableWebUi ? "preview" : "deferred",
    runtimeApi = true,
    realBt = LabBtOptions.IsRealBtEnabled,
    tcpEtchTunnel = TcpEtchTunnelOptions.Enabled,
    tcpEtchPorts = TcpEtchTunnelOptions.Enabled ? TcpEtchTunnelOptions.ListenPorts : null,
    port = 38304
}));

app.MapGet("/doctor", async (EnvironmentDoctor doctor, CancellationToken ct) =>
{
    var report = await doctor.RunAsync(ct);
    return Results.Json(report);
});

app.MapHuRuntimeApi();
app.MapCaptureApi();
app.MapBluetoothHardwareApi();
app.MapLabMenu();
app.MapLabCdsApi();

app.Run();

public partial class Program;
