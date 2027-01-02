using iDriveSim.Hosting;

namespace iDriveSim.Web.Api;

public static class LabCdsApi
{
    public static IEndpointRouteBuilder MapLabCdsApi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/lab/cds", (HttpContext http, CdsLabHub hub) =>
            Gate(http, () => Results.Json(hub.Snapshot(), HuRuntimeApi.JsonOptions)));
        app.MapPost("/api/lab/cds", async (HttpContext http, CdsLabHub hub) =>
            await Gate(http, async () =>
            {
                using var reader = new StreamReader(http.Request.Body);
                var body = await reader.ReadToEndAsync(http.RequestAborted);
                if (!hub.TryPostValues(body, out var error, out var code))
                    return Results.Json(new { error }, statusCode: code);
                return Results.Json(hub.Snapshot(), HuRuntimeApi.JsonOptions);
            }));
        app.MapPost("/api/lab/cds/scenario", async (HttpContext http, CdsLabHub hub) =>
            await Gate(http, async () =>
            {
                using var reader = new StreamReader(http.Request.Body);
                var body = await reader.ReadToEndAsync(http.RequestAborted);
                if (!hub.TryScenarioCommand(body, out var error, out var code))
                    return Results.Json(new { error }, statusCode: code);
                return Results.Json(hub.Snapshot(), HuRuntimeApi.JsonOptions);
            }));
        app.MapPost("/api/lab/cds/control", async (HttpContext http, CdsLabHub hub) =>
            await Gate(http, async () =>
            {
                var form = await http.Request.ReadFromJsonAsync<ControlDto>(http.RequestAborted);
                if (form is null) return Results.BadRequest();
                hub.ApplyManualControl(form.SpeedKmh, form.Throttle, form.Brake, form.Clutch, form.Release);
                return Results.Json(hub.Snapshot(), HuRuntimeApi.JsonOptions);
            }));
        return app;
    }

    private sealed record ControlDto(
        double? SpeedKmh,
        bool? Throttle,
        bool? Brake,
        bool? Clutch,
        bool Release);

    private static IResult Gate(HttpContext http, Func<IResult> next)
    {
        http.Response.Headers.CacheControl = "no-store";
        return CaptureLocalAccess.IsAllowed(http) ? next() : Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Gate(HttpContext http, Func<Task<IResult>> next)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!CaptureLocalAccess.IsAllowed(http))
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        return await next();
    }
}