using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;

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

        return app;
    }
}
