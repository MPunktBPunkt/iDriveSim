using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using iDriveSim.Core.Runtime;
using iDriveSim.Hosting;
using iDriveSim.Hosting.Capture;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace iDriveSim.Web.Tests;

public sealed class CaptureWorkflowTests
{
    [Fact]
    public async Task Two_clients_share_a_capture_and_finalize_private_artifacts_without_wire_traffic()
    {
        var root = NewCaptureRoot();
        try
        {
            await using var app = new WebApplicationFactory<Program>();
            await using var host = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<BluetoothCapture>();
                services.AddSingleton(_ => new BluetoothCapture(root, realBluetooth: false));
                // A developer's real-BT environment may have registered the startup listener.
                if (services.SingleOrDefault(d => d.ImplementationType == typeof(LabBtSessionHostedService)) is { } listener)
                    services.Remove(listener);
                services.RemoveAll<IBluetoothPairingBackend>();
            }));
            using var operatorClient = LocalClient(host.Server);
            using var observer = LocalClient(host.Server);
            operatorClient.DefaultRequestHeaders.Add("X-iDriveSim-Capture", "1");

            using var start = await operatorClient.PostAsync("/api/capture/start", null);
            var started = await start.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CaptureStatus>();
            Assert.NotNull(started);
            Assert.Equal("recording", started.State);
            Assert.False(string.IsNullOrEmpty(started.RunId));
            var directory = Path.Combine(root, started.RunId!);
            Assert.Equal(directory, started.Directory);

            const string label = "before controller rotation";
            using var marker = await operatorClient.PostAsJsonAsync("/api/capture/marker", new { label });
            Assert.Equal(HttpStatusCode.NoContent, marker.StatusCode);
            using var action = await operatorClient.PostAsJsonAsync("/api/commands", new { action = "RotateClockwise" });
            Assert.Equal(HttpStatusCode.OK, action.StatusCode);

            var status = await observer.GetFromJsonAsync<CaptureStatus>("/api/capture/status");
            Assert.NotNull(status);
            Assert.Equal(started.RunId, status.RunId);
            Assert.Equal("recording", status.State);

            // A known MIME type and an existing raw file make a static-file leak observable even without HCI.
            const string rawProbe = "raw/private-probe.txt";
            await File.WriteAllTextAsync(Path.Combine(directory, rawProbe), "static-file probe");
            using var stopRequest = new HttpRequestMessage(HttpMethod.Post, "/api/capture/stop");
            stopRequest.Headers.Add("X-iDriveSim-Capture", "1");
            using var stop = await observer.SendAsync(stopRequest);
            var stopped = await stop.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CaptureStatus>();
            Assert.NotNull(stopped);
            Assert.Equal(started.RunId, stopped.RunId);
            Assert.Equal("partial", stopped.State);
            Assert.Equal("unavailable", stopped.Hci);

            var events = await observer.GetFromJsonAsync<CaptureEvent[]>("/api/capture/events");
            Assert.NotNull(events);
            AssertLocalEvidence(events, label);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var journal = await File.ReadAllLinesAsync(Path.Combine(directory, "events.jsonl"));
            AssertLocalEvidence(journal.Select(line => JsonSerializer.Deserialize<CaptureEvent>(line, json)!).ToArray(), label);

            foreach (var prefix in new[] { "", "/api/capture", $"/{started.RunId}", $"/.lab-logs/bluetooth/{started.RunId}",
                $"/TestResults/{Path.GetFileName(root)}/{started.RunId}" })
            foreach (var file in new[] { "manifest.json", rawProbe })
            {
                using var response = await observer.GetAsync($"{prefix}/{file}");
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }

            var report = await observer.GetStringAsync("/api/capture/report");
            var diagnosis = Path.Combine(directory, "diagnose.md");
            Assert.True(File.Exists(diagnosis), $"Missing diagnose.md: {stopped.Issue}");
            Assert.Equal(await File.ReadAllTextAsync(diagnosis), report);
            Assert.Contains("action=RotateClockwise", report);
            Assert.Contains("kein gemeinsam belegter Wire-Verweis", report);

            using var manifest = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory, "manifest.json")));
            var final = manifest.RootElement;
            Assert.True(final.GetProperty("finalized").GetBoolean());
            Assert.Equal(stopped.RunId, final.GetProperty("runId").GetString());
            Assert.Equal(stopped.State, final.GetProperty("state").GetString());
            foreach (var file in new[] { "events.jsonl", "diagnose.md" })
            {
                var entry = Assert.Single(final.GetProperty("artifacts").EnumerateArray(), a => a.GetProperty("path").GetString() == file);
                var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, file));
                Assert.Equal(bytes.LongLength, entry.GetProperty("bytes").GetInt64());
                Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), entry.GetProperty("sha256").GetString());
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void AssertLocalEvidence(CaptureEvent[] events, string label)
    {
        Assert.Single(events, e => e.Layer == "marker" && e.Name == "marker" && e.Origin == "operator" && e.Detail == label);
        Assert.Single(events, e => e.Layer == "ui" && e.Name == "ui_input" && e.Origin == "hu-runtime/local" && e.Detail == "action=RotateClockwise");
        Assert.All(events, e =>
        {
            Assert.Equal("internal", e.Direction);
            Assert.Null(e.Connection);
            Assert.Null(e.Reference);
        });
    }

    private static HttpClient LocalClient(TestServer server) =>
        new(server.CreateHandler(ctx => ctx.Connection.RemoteIpAddress = IPAddress.Loopback)) { BaseAddress = server.BaseAddress };

    private static string NewCaptureRoot()
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "iDriveSim.sln"))) repo = repo.Parent;
        if (repo == null) throw new DirectoryNotFoundException("Cannot locate iDriveSim.sln for workspace TestResults.");
        return Path.Combine(repo.FullName, "TestResults", $"web-capture-{Guid.NewGuid():N}");
    }
}
