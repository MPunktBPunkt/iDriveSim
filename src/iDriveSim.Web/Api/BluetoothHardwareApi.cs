using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Web.Api;

public static class BluetoothHardwareApi
{
    public static IEndpointRouteBuilder MapBluetoothHardwareApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/bluetooth");
        api.MapGet("/hardware", (HttpContext http, CancellationToken ct) => Probe(http, pin: false, ct));
        api.MapPost("/hardware/pin", (HttpContext http, CancellationToken ct) => Probe(http, pin: true, ct));
        return app;
    }

    private static async Task<IResult> Probe(HttpContext http, bool pin, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        try
        {
            var json = await new BluetoothIdentityHost().RunAsync(pin ? "pin" : "scan", cancellationToken)
                .ConfigureAwait(false);
            return Results.Text(json, "application/json");
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or FileNotFoundException or IOException)
        {
            return Results.Json(new
            {
                ok = false,
                summary = ex.Message,
                error = ex.Message,
                adapters = Array.Empty<object>(),
                serial = Array.Empty<object>()
            });
        }
    }
}
