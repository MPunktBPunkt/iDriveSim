using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;
using Microsoft.AspNetCore.Mvc.Testing;

namespace iDriveSim.Web.Tests;

public class HuRuntimeApiTests
{
    private static WebApplicationFactory<Program> CreateFactory() => new();

    [Fact]
    public async Task Get_state_returns_media_sources_defaults()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/state");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("navigation").GetProperty("currentScreenId").GetString()
            .Should().Be(ScreenIds.MediaSources);
        root.GetProperty("media").GetProperty("activeSourceId").GetString()
            .Should().Be(FakeMediaSourceProvider.FmId);
        root.GetProperty("navigation").GetProperty("selectedItemId").GetString()
            .Should().Be(FakeMediaSourceProvider.FmId);
        root.GetProperty("media").GetProperty("sources").GetArrayLength().Should().Be(8);
    }

    [Fact]
    public async Task Get_screens_current_projects_media_sources()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/screens/current");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("id").GetString().Should().Be(ScreenIds.MediaSources);
        root.GetProperty("selectedItemId").GetString().Should().Be(FakeMediaSourceProvider.FmId);
        root.GetProperty("items").GetArrayLength().Should().Be(8);

        var fm = root.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetString() == FakeMediaSourceProvider.FmId);
        fm.GetProperty("status").GetString().Should().Be("active");
    }

    [Fact]
    public async Task Post_commands_rotate_clockwise_moves_selection_keeps_active()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/commands", new { action = "RotateClockwise" });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("applied").GetString().Should().Be("RotateClockwise");
        root.GetProperty("state").GetProperty("navigation").GetProperty("selectedItemId").GetString()
            .Should().Be(FakeMediaSourceProvider.AmId);
        root.GetProperty("state").GetProperty("media").GetProperty("activeSourceId").GetString()
            .Should().Be(FakeMediaSourceProvider.FmId);
        root.GetProperty("screen").GetProperty("selectedItemId").GetString()
            .Should().Be(FakeMediaSourceProvider.AmId);

        var diagnostics = await client.GetAsync("/api/diagnostics");
        diagnostics.StatusCode.Should().Be(HttpStatusCode.OK);
        using var diagDoc = JsonDocument.Parse(await diagnostics.Content.ReadAsStringAsync());
        diagDoc.RootElement.GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Post_commands_rejects_unknown_action()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/commands", new { action = "LongPress" });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("error").GetString().Should().Be("unknown_action");
    }

    [Fact]
    public async Task Health_reports_runtime_api_and_preview_ui()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("runtimeApi").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("ui").GetString().Should().Be("preview");
    }

    [Fact]
    public async Task Root_serves_hu_preview_html()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var response = await client.GetAsync("/");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("data-tab=\"debug\"");
        html.Should().Contain("preview.js");
        html.Should().Contain("debug.js");
    }
}
