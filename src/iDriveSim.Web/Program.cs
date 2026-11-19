using iDriveSim.Hosting;
using iDriveSim.Web.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddIDriveSimCore();
builder.Services.Configure<SimulatorOptions>(o =>
{
    o.HttpPort = 38304;
    o.EnableWebUi = false;
});

var port = builder.Configuration.GetValue("urls", (string?)null)
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS")
    ?? "http://0.0.0.0:38304";
builder.WebHost.UseUrls(port.Contains("://") ? port : $"http://0.0.0.0:{port}");

var app = builder.Build();

app.MapGet("/", () => Results.Text(
    "iDriveSim API — HU runtime projection on /api/state, /api/screens/current, /api/commands. Web UI still deferred. Port 38304.\n",
    "text/plain"));

app.MapGet("/health", () => Results.Json(new
{
    status = "ok",
    product = "iDriveSim",
    ui = "deferred",
    runtimeApi = true,
    port = 38304
}));

app.MapGet("/doctor", async (EnvironmentDoctor doctor, CancellationToken ct) =>
{
    var report = await doctor.RunAsync(ct);
    return Results.Json(report);
});

app.MapHuRuntimeApi();

app.Run();

public partial class Program;
