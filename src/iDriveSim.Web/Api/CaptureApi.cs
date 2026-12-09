using System.Text;
using System.Text.Json;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.Web.Api;

public static class CaptureApi
{
    private const int MaxMarkerBytes = 1024;

    public static IEndpointRouteBuilder MapCaptureApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/capture");
        api.MapGet("/status", (HttpContext http, BluetoothCapture capture) =>
            Gate(http, () => Results.Json(capture.Status, HuRuntimeApi.JsonOptions)));
        api.MapGet("/events", (HttpContext http, BluetoothCapture capture) =>
            Gate(http, () => Results.Json(capture.Recent(), HuRuntimeApi.JsonOptions)));
        api.MapGet("/report", (HttpContext http, BluetoothCapture capture) => Gate(http, () =>
            capture.Report() is { } report
                ? Results.Text(report, "text/markdown", Encoding.UTF8)
                : Results.NoContent()));
        api.MapPost("/start", (HttpContext http, BluetoothCapture capture) =>
            Gate(http, () => Mutation(http, () => Results.Json(capture.StartAsync().GetAwaiter().GetResult(), HuRuntimeApi.JsonOptions))));
        api.MapPost("/stop", async (HttpContext http, BluetoothCapture capture) =>
            await Gate(http, () => Stop(http, capture)));
        api.MapPost("/marker", async (HttpContext http, BluetoothCapture capture) =>
            await Gate(http, () => Marker(http, capture)));
        return app;
    }

    private static IResult Gate(HttpContext http, Func<IResult> next)
    {
        http.Response.Headers.CacheControl = "no-store";
        return CaptureLocalAccess.IsAllowed(http) ? next() : Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private static async Task Gate(HttpContext http, Func<Task<IResult>> next)
    {
        http.Response.Headers.CacheControl = "no-store";
        var result = CaptureLocalAccess.IsAllowed(http)
            ? await next()
            : Results.StatusCode(StatusCodes.Status403Forbidden);
        await result.ExecuteAsync(http);
    }

    private static IResult Mutation(HttpContext http, Func<IResult> next) =>
        HasCaptureHeader(http) ? next() : Results.StatusCode(StatusCodes.Status403Forbidden);

    private static async Task<IResult> Stop(HttpContext http, BluetoothCapture capture) =>
        HasCaptureHeader(http)
            ? Results.Json(await capture.StopAsync(), HuRuntimeApi.JsonOptions)
            : Results.StatusCode(StatusCodes.Status403Forbidden);

    private static bool HasCaptureHeader(HttpContext http) =>
        string.Equals(http.Request.Headers["X-iDriveSim-Capture"].ToString(), "1", StringComparison.Ordinal);

    private static async Task<IResult> Marker(HttpContext http, BluetoothCapture capture)
    {
        if (!HasCaptureHeader(http))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!IsJson(http.Request.ContentType))
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var body = await ReadLimited(http.Request.Body);
        if (body is null)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        string? label;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("label", out var node)
                || node.ValueKind != JsonValueKind.String)
            {
                return Results.BadRequest();
            }

            label = node.GetString();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or DecoderFallbackException or InvalidOperationException)
        {
            return Results.BadRequest();
        }

        if (!IsLabel(label))
        {
            return Results.BadRequest();
        }

        return capture.Mark(label!)
            ? Results.NoContent()
            : Results.StatusCode(StatusCodes.Status409Conflict);
    }

    private static bool IsJson(string? contentType) =>
        contentType is not null
        && contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);

    private static bool IsLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return false;
        }

        var text = label.Trim();
        return text.Length is >= 1 and <= 80
            && text.All(c => !char.IsControl(c) && c is not '\u2028' and not '\u2029')
            && text.All(c => !char.IsSurrogate(c));
    }

    private static async Task<byte[]?> ReadLimited(Stream body)
    {
        var buffer = new byte[MaxMarkerBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await body.ReadAsync(buffer.AsMemory(read));
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read > MaxMarkerBytes ? null : buffer[..read];
    }
}
