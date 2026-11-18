using iDriveSim.Hosting;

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
    "iDriveSim API — Web UI deferred. Planned port 38304. Try /health and /doctor.\n",
    "text/plain"));

app.MapGet("/health", () => Results.Json(new
{
    status = "ok",
    product = "iDriveSim",
    ui = "deferred",
    port = 38304
}));

app.MapGet("/doctor", async (EnvironmentDoctor doctor, CancellationToken ct) =>
{
    var report = await doctor.RunAsync(ct);
    return Results.Json(report);
});

app.Run();

public partial class Program;
