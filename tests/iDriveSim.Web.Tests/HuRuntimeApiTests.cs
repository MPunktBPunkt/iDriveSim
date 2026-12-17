using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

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
        root.GetProperty("media").GetProperty("sources").EnumerateArray()
            .Select(source => source.GetProperty("id").GetString())
            .Should().Equal(FakeMediaSourceProvider.CreateDefaultSources().Select(source => source.Id));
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
        root.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString())
            .Should().Equal(FakeMediaSourceProvider.CreateDefaultSources().Select(source => source.Id));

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
    public async Task Rhmi_preview_model_lists_structure_without_raw_bytes_or_idents()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var runtime = factory.Services.GetRequiredService<HuRuntime>();
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52,
            0, 0, 0, 48, 0, 0, 0, 48, 8, 6, 0, 0, 0 };
        runtime.Graphics.Upsert("00112233445566aa", "Lab Console", "icon", "image/png", png);
        var app = FakeMediaSourceProvider.FromConnectedApp("Lab Console", null, null, "/api/phone-graphics/00112233445566aa");
        runtime.ApplyPhoneSession(new("s", "tcp-etch-tunnel", "Authenticated", null, 1, [app], 1, 0, null, 0, null, null));
        runtime.RhmiPreview.Publish("s",
        [
            new RhmiPreviewApp("lab.console", "OnlineServices", RhmiPreviewStore.Rejected,
                [new RhmiPreviewState(5, "hmiState", 7, null, true,
                    [new RhmiPreviewComponent(11, "button", false, 8, null, null, [], true, true, true)])])
        ]);

        var json = await client.GetStringAsync("/api/rhmi/preview-model");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        root.GetProperty("status").GetString().Should().Be("rejected");
        root.GetProperty("display").GetProperty("width").GetInt32().Should().Be(800);
        root.GetProperty("display").GetProperty("height").GetInt32().Should().Be(480);
        root.GetProperty("layoutEvidence").GetString().Should().Be("INFERENCE");
        root.GetProperty("registered")[0].GetProperty("iconUrl").GetString()
            .Should().Be("/api/phone-graphics/00112233445566aa");
        var graphic = root.GetProperty("graphics").EnumerateArray()
            .Single(g => g.GetProperty("id").GetString() == "00112233445566aa");
        graphic.GetProperty("width").GetInt32().Should().Be(48);
        root.GetProperty("apps")[0].GetProperty("appId").GetString().Should().Be("lab.console");
        var evidence = root.GetProperty("evidence");
        evidence.GetProperty("structure").GetProperty("evidence").GetString().Should().Be("PHONE_INPUT");
        evidence.GetProperty("texts").GetProperty("evidence").GetString().Should().Be("PHONE_INPUT");
        evidence.GetProperty("geometry").GetProperty("evidence").GetString().Should().Be("CAR_MEASURED");
        evidence.GetProperty("layout").GetProperty("evidence").GetString().Should().Be("MODEL");
        var rejection = root.GetProperty("apps")[0].GetProperty("rejection");
        rejection.GetProperty("evidence").GetString().Should().Be("SIM_RULE");
        rejection.GetProperty("claim").GetString().Should().Be("F20-RHMI-003");
        json.Should().NotContain(Convert.ToBase64String(png)).And.NotContain("base64")
            .And.NotContain("\"ident").And.NotContain("\"handle").And.NotContain("\"bytes");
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
        html.Should().Contain("rhmi-preview.js").And.Contain("id=\"rhmi-preview-canvas\" width=\"800\" height=\"480\"");
    }
}
