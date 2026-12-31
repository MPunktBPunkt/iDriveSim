using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Hosting;

namespace iDriveSim.Web.Api;

public static class HuRuntimeApi
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IEndpointRouteBuilder MapHuRuntimeApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/state", (HuRuntime runtime) =>
        {
            runtime.Tick();
            return Results.Json(runtime.State, JsonOptions);
        });

        api.MapGet("/screens/current", (HuRuntime runtime) =>
        {
            var screen = runtime.ProjectCurrentScreen();
            return screen is null
                ? Results.Json(
                    new
                    {
                        error = "screen_not_projected",
                        screenId = runtime.State.Navigation.CurrentScreenId,
                        detail = "No projector for current screen (UNKNOWN/unimplemented)."
                    },
                    JsonOptions,
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Json(screen, JsonOptions);
        });

        api.MapPost("/commands", (CommandRequest? body, HuRuntime runtime) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.Action))
            {
                return Results.Json(
                    new { error = "action_required", detail = "Body must include Action (ControllerAction name)." },
                    JsonOptions,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            if (!Enum.TryParse<ControllerAction>(body.Action, ignoreCase: true, out var action))
            {
                return Results.Json(
                    new
                    {
                        error = "unknown_action",
                        detail = $"'{body.Action}' is not a ControllerAction.",
                        allowed = Enum.GetNames<ControllerAction>()
                    },
                    JsonOptions,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            runtime.Apply(action);
            return Results.Json(
                new
                {
                    applied = action.ToString(),
                    state = runtime.State,
                    screen = runtime.ProjectCurrentScreen()
                },
                JsonOptions);
        });

        api.MapGet("/diagnostics", (DiagnosticEventCollector collector) =>
            Results.Json(collector.Snapshot(), JsonOptions));

        api.MapGet("/phone-graphics", (HuRuntime runtime) =>
            Results.Json(runtime.Graphics.List(), JsonOptions));

        api.MapGet("/phone-graphics/{id}", (string id, HuRuntime runtime) =>
        {
            var graphic = runtime.Graphics.TryGet(id);
            return graphic is null
                ? Results.NotFound()
                : Results.Bytes(graphic.Value.Bytes, graphic.Value.ContentType);
        });

        api.MapGet("/rhmi/live-frame", (HuRuntime runtime) =>
        {
            var frame = runtime.RhmiLive.Current;
            return frame is null
                ? Results.Json(new { error = "no_live_frame" }, JsonOptions, statusCode: StatusCodes.Status404NotFound)
                : Results.Json(frame, JsonOptions);
        });

        // Model for the schematic 800x480 preview. Structure only: no raw bytes, no idents or handles.
        api.MapGet("/rhmi/preview-model", (HuRuntime runtime) =>
        {
            var apps = runtime.RhmiPreview.Apps;
            return Results.Json(
                new
                {
                    display = new { width = 800, height = 480, claim = "F20-CAPS-001" },
                    layoutEvidence = "INFERENCE",
                    // DESCRIPTION and setData come from the phone, not from the vehicle.
                    evidence = new
                    {
                        structure = new { evidence = "PHONE_INPUT", source = "rhmi_setResource DESCRIPTION" },
                        texts = new { evidence = "PHONE_INPUT", source = "rhmi_setData" },
                        geometry = new { evidence = "CAR_MEASURED", claim = "F20-CAPS-001" },
                        layout = new { evidence = "MODEL", note = "Anordnung und Darstellung vom Simulator, nicht gemessen" },
                        rejection = new { evidence = "SIM_RULE", claim = "F20-RHMI-003" }
                    },
                    knownSizes = new
                    {
                        icon = new[] { 48, 48 },
                        cover = new[] { 320, 320 },
                        playlist = new[] { 65, 51 }
                    },
                    status = apps.Count == 0 ? "none"
                        : apps.All(app => app.Status == RhmiPreviewStore.Rejected) ? RhmiPreviewStore.Rejected
                        : RhmiPreviewStore.Accepted,
                    claims = new
                    {
                        rejected = new[] { "F20-RHMI-001", "F20-RHMI-003" },
                        registration = "F20-AM-001",
                        appStart = "F20-AM-002"
                    },
                    registered = (runtime.State.Media.PhoneSession?.Apps ?? []).Select(app => new
                    {
                        appId = app.Id,
                        label = app.Label,
                        iconUrl = app.Icon.StartsWith("/api/phone-graphics/", StringComparison.Ordinal) ? app.Icon : null
                    }),
                    graphics = runtime.Graphics.List().Select(graphic => new
                    {
                        graphic.Id,
                        graphic.Kind,
                        graphic.ContentType,
                        graphic.Width,
                        graphic.Height
                    }),
                    // Only the simulator rule is known here; field rejections cover two other DESCRIPTIONs (F20-RHMI-001).
                    apps = apps.Select(app => new
                    {
                        app.AppId,
                        app.ApplicationType,
                        app.Status,
                        rejection = app.Status == RhmiPreviewStore.Rejected
                            ? new { evidence = "SIM_RULE", claim = "F20-RHMI-003" }
                            : null,
                        app.States
                    })
                },
                JsonOptions);
        });

        api.MapPost("/lab/inject-frame", async (HttpRequest request, HuRuntime runtime) =>
        {
            byte[]? bytes = null;
            string? contentType = request.ContentType;
            if (request.HasFormContentType)
            {
                var form = await request.ReadFormAsync();
                if (form.Files.Count > 0)
                {
                    await using var stream = form.Files[0].OpenReadStream();
                    using var mem = new MemoryStream();
                    await stream.CopyToAsync(mem);
                    bytes = mem.ToArray();
                    contentType ??= form.Files[0].ContentType;
                }

                contentType ??= form["contentType"];
            }
            else
            {
                using var mem = new MemoryStream();
                await request.Body.CopyToAsync(mem);
                bytes = mem.ToArray();
            }

            if (bytes is null || bytes.Length == 0)
            {
                return Results.Json(
                    new { error = "image_required", detail = "POST JPEG/PNG body or multipart file." },
                    JsonOptions,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            if (string.IsNullOrWhiteSpace(contentType))
            {
                contentType = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8
                    ? "image/jpeg"
                    : "image/png";
            }

            var mirror = string.Equals(request.Query["mirror"], "1", StringComparison.Ordinal)
                || string.Equals(request.Query["profile"], "screen-mirror", StringComparison.OrdinalIgnoreCase);
            var handle = int.TryParse(request.Query["handle"], out var h)
                ? h
                : mirror ? ScreenMirrorRhmiSpine.F20Handle : 23;
            var modelId = int.TryParse(request.Query["modelId"], out var m)
                ? m
                : mirror ? ScreenMirrorRhmiSpine.ModelFullscreenImage : 1;
            runtime.RhmiLive.Publish(handle, modelId, bytes, contentType);
            runtime.Graphics.Upsert(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16].ToLowerInvariant(),
                "Injected frame",
                "live-frame",
                contentType,
                bytes);
            return Results.Json(
                new { applied = "inject-frame", handle, modelId, bytes = bytes.Length, frame = runtime.RhmiLive.Current },
                JsonOptions);
        });

        // Demo / lab: project B3 Field AM apps + Music Now Playing into the HU preview
        // without a live phone (wire path uses the same RhmiHuProjection).
        api.MapPost("/runtime/b3-demo", (HuRuntime runtime) =>
        {
            RhmiHuProjection.ProjectB3Demo(runtime);
            return Results.Json(
                new
                {
                    applied = "b3-demo",
                    amApps = runtime.State.Media.Sources
                        .Where(s => s.Id.StartsWith("app.", StringComparison.Ordinal))
                        .Select(s => s.Label),
                    nowPlaying = runtime.State.Media.NowPlaying,
                    screen = runtime.ProjectCurrentScreen()
                },
                JsonOptions);
        });

        api.MapPost("/runtime/music-now-playing", (MusicNowPlayingRequest? body, HuRuntime runtime) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.Source))
            {
                return Results.Json(
                    new { error = "source_required" },
                    JsonOptions,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            runtime.ApplyMusicNowPlaying(new Core.Media.NowPlayingInfo(
                SourceId: body.SourceId ?? "app.music",
                HeaderTitle: body.Source,
                StatusLine: body.Playing == true ? "Playing" : null,
                Artist: body.Artist,
                TrackTitle: body.Title));
            return Results.Json(
                new { applied = "music-now-playing", state = runtime.State.Media.NowPlaying },
                JsonOptions);
        });

        return app;
    }
}

public sealed class MusicNowPlayingRequest
{
    public string? SourceId { get; set; }
    public string? Source { get; set; }
    public string? Artist { get; set; }
    public string? Title { get; set; }
    public bool? Playing { get; set; }
}
