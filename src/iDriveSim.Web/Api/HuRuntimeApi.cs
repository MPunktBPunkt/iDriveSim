using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Diagnostics;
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
