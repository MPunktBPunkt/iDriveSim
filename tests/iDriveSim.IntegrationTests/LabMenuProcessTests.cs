using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace iDriveSim.IntegrationTests;

public class LabMenuProcessTests
{
    private const string SourceId = "lab.menu.pidrive";
    private const string MediaScreen = "media.sources";
    private const string MenuScreen = "lab.menu";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task Preview_drives_real_menu_and_reloads_an_extended_definition_after_process_loss()
    {
        var root = ProjectRoot();
        var example = Path.Combine(root, "examples", "pidrive-menu.json");
        var temp = CreateTempDirectory(root);
        try
        {
            await using var web = Start(root, temp, "iDriveSim.Web",
                "--urls", "http://127.0.0.1:0", "--contentRoot", Path.Combine(root, "src", "iDriveSim.Web"));
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                BaseAddress = await web.ListeningAddress(),
                Timeout = TimeSpan.FromSeconds(5)
            };
            Assert.False((await Get(http, "/health")).GetProperty("realBt").GetBoolean());
            var socket = new UriBuilder(http.BaseAddress!) { Scheme = "ws", Path = "/api/lab/menu" }.Uri.AbsoluteUri;
            var before = await Sources(http, registered: false);
            var baseline = Ids(before);

            await using (var app = Start(root, temp, "iDriveSim.MenuApp", example, socket))
            {
                await OpenMenu(http);
                await Command(http, "Press");
                await Page(http, "PiDrive", "now-playing", "Keine Wiedergabe aktiv.");
                await EnterSources(http);
                await Command(http, "Press");
                await Page(http, "Quellen", "webradio", "Webradio ausgewählt.");
                await Rotate(http, "RotateClockwise", "dab");
                var atEnd = await Command(http, "RotateClockwise");
                Assert.Equal("dab", Text(atEnd, "selectedItemId")); // Disabled Bluetooth is last.
                await Command(http, "Press");
                await Page(http, "Quellen", "dab", "DAB ausgewählt.");
                await Command(http, "Back");
                await Page(http, "PiDrive", "sources");
                await Command(http, "Back");
                Assert.Equal(SourceId, Text(await Sources(http, registered: true), "selectedItemId"));

                // Drop the socket while a page is displayed, not after a voluntary exit.
                await OpenMenu(http);
                await app.KillAndDrain();
                Assert.Equal(new[]
                {
                    "activate pageId=home itemId=now-playing action=now-playing",
                    "activate pageId=home itemId=sources",
                    "activate pageId=sources itemId=webradio action=webradio",
                    "activate pageId=sources itemId=dab action=dab"
                }, app.Activations());
            }

            Assert.Equal(baseline, Ids(await Sources(http, registered: false)));

            // Only the JSON changes. The executable, HU and source id stay the same.
            var extensionId = $"entry-{Guid.NewGuid():N}";
            var action = $"action-{Guid.NewGuid():N}";
            const string label = "Neue JSON-Quelle";
            const string status = "JSON-Quelle läuft.";
            var extended = JsonNode.Parse(await File.ReadAllTextAsync(example))!;
            var items = extended["pages"]!.AsArray().Single(p => (string?)p!["id"] == "sources")!["items"]!.AsArray();
            items.Add(new JsonObject { ["id"] = extensionId, ["label"] = label, ["action"] = action, ["status"] = status });
            var extendedFile = Path.Combine(temp, "extended.json");
            await File.WriteAllTextAsync(extendedFile, extended.ToJsonString());

            await using (var restarted = Start(root, temp, "iDriveSim.MenuApp", extendedFile, socket))
            {
                await OpenMenu(http);
                var page = await EnterSources(http);
                Assert.Equal(label, Text(Item(page, extensionId), "label"));
                await Rotate(http, "RotateClockwise", "dab");
                await Rotate(http, "RotateClockwise", extensionId); // Skips disabled entry between these two.
                await Rotate(http, "RotateCounterClockwise", "dab");
                await Rotate(http, "RotateClockwise", extensionId);
                var previousEvents = (await Get(http, "/api/diagnostics")).GetArrayLength();
                await Command(http, "Press");
                await Page(http, "Quellen", extensionId, status);
                await Rotate(http, "RotateCounterClockwise", "dab"); // Back carries current focus, not the last activation.
                await Command(http, "Back");
                await Page(http, "PiDrive", "sources");
                var events = (await Get(http, "/api/diagnostics")).EnumerateArray().Skip(previousEvents).ToArray();
                Assert.Contains(events, e => Text(e, "eventType") == "controller-action" && Text(e, "trigger") == "Press");
                Assert.Contains(events, e => Text(e, "eventType") == "controller-action" && Text(e, "trigger") == "Back");
                Assert.Contains(events, e => IsMenuInput(e, "activate", extensionId));
                Assert.Contains(events, e => IsMenuInput(e, "back", "dab"));
                Assert.Contains(events, e => Text(e, "eventType")!.Contains("screen", StringComparison.OrdinalIgnoreCase)
                    && e.ToString().Contains("home", StringComparison.OrdinalIgnoreCase));
                await Command(http, "Back");
                var sources = await Sources(http, registered: true);
                Assert.Equal(SourceId, Text(sources, "selectedItemId"));
                Assert.Equal(baseline, Ids(sources).Where(id => id != SourceId).ToArray());
                await restarted.KillAndDrain();
                Assert.Equal(new[] { "activate pageId=home itemId=sources",
                    $"activate pageId=sources itemId={extensionId} action={action}" }, restarted.Activations());
            }
            Assert.Equal(baseline, Ids(await Sources(http, registered: false)));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Theory]
    [InlineData(true, "now-playing")]
    [InlineData(false, "unknown-page")]
    public async Task Menu_cli_rejects_invalid_json_definition(bool duplicate, string offendingId)
    {
        var root = ProjectRoot();
        var temp = CreateTempDirectory(root);
        try
        {
            var menu = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(root, "examples", "pidrive-menu.json")))!;
            var entries = menu["pages"]![0]!["items"]!.AsArray();
            if (duplicate) entries.Add(entries[0]!.DeepClone());
            else entries[1]!["targetPageId"] = offendingId;
            var file = Path.Combine(temp, "invalid.json");
            await File.WriteAllTextAsync(file, menu.ToJsonString());

            await using var cli = Start(root, temp, "iDriveSim.MenuApp", "--validate", file);
            Assert.NotEqual(0, await cli.WaitAndDrain());
            Assert.Contains(offendingId, cli.Stderr);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static async Task OpenMenu(HttpClient http)
    {
        var sources = await Sources(http, registered: true);
        Assert.Equal("PiDrive", Text(Item(sources, SourceId), "label"));
        var ids = Ids(sources);
        var focus = Array.IndexOf(ids, Text(sources, "selectedItemId"));
        Assert.InRange(focus, 0, ids.Length - 1);
        var direction = focus < Array.IndexOf(ids, SourceId) ? "RotateClockwise" : "RotateCounterClockwise";
        for (var n = 0; n < ids.Length && Text(sources, "selectedItemId") != SourceId; n++)
            sources = await Command(http, direction);
        Assert.Equal(SourceId, Text(sources, "selectedItemId"));
        await Command(http, "Press");
        var home = await Page(http, "PiDrive", "now-playing");
        Assert.Equal("Aktuelle Wiedergabe", Text(Item(home, "now-playing"), "label"));
        Assert.Equal("Quellen", Text(Item(home, "sources"), "label"));
    }

    private static async Task<JsonElement> EnterSources(HttpClient http)
    {
        await Rotate(http, "RotateClockwise", "sources");
        await Command(http, "Press");
        var page = await Page(http, "Quellen", "webradio");
        Assert.Equal("Webradio", Text(Item(page, "webradio"), "label"));
        Assert.Equal("DAB", Text(Item(page, "dab"), "label"));
        var bluetooth = Item(page, "bluetooth");
        Assert.Equal("Bluetooth", Text(bluetooth, "label"));
        Assert.False(bluetooth.GetProperty("enabled").GetBoolean());
        return page;
    }

    private static async Task Rotate(HttpClient http, string direction, string expectedFocus) =>
        Assert.Equal(expectedFocus, Text(await Command(http, direction), "selectedItemId"));

    private static async Task<JsonElement> Sources(HttpClient http, bool registered)
    {
        var screen = await WaitScreen(http, $"Media/Radio, PiDrive registriert={registered}", s =>
            Text(s, "id") == MediaScreen && Ids(s).Contains(SourceId) == registered);
        if (registered) Assert.Single(Ids(screen), id => id == SourceId);
        return screen;
    }

    private static Task<JsonElement> Page(HttpClient http, string title, string focus, string? status = null) =>
        WaitScreen(http, $"Lab-Menü '{title}', Fokus '{focus}', Status '{status}'", s =>
            Text(s, "id") == MenuScreen && Text(s, "title") == title && Text(s, "selectedItemId") == focus &&
            (status is null || Text(s, "subtitle") == status));

    private static async Task<JsonElement> WaitScreen(HttpClient http, string expected, Func<JsonElement, bool> matches)
    {
        var watch = Stopwatch.StartNew();
        JsonElement screen;
        do
        {
            using var response = await http.GetAsync("/api/screens/current");
            // Like preview.js: an outstanding first WebSocket reply may not yet have a projected screen.
            if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
            screen = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (response.IsSuccessStatusCode && matches(screen)) return screen;
            await Task.Delay(50);
        } while (watch.Elapsed < Timeout);
        throw new TimeoutException($"Erwartet: {expected}. Letzter Screen: {screen}");
    }

    private static async Task<JsonElement> Get(HttpClient http, string path) =>
        await http.GetFromJsonAsync<JsonElement>(path);

    private static async Task<JsonElement> Command(HttpClient http, string action)
    {
        using var response = await http.PostAsJsonAsync("/api/commands", new { action });
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(action, Text(json, "applied"));
        return json.TryGetProperty("screen", out var screen) ? screen : default;
    }

    private static string? Text(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static bool IsMenuInput(JsonElement e, string action, string itemId) =>
        Text(e, "eventType") != "controller-action" && e.ToString().Contains(action, StringComparison.OrdinalIgnoreCase)
        && e.ToString().Contains("sources", StringComparison.Ordinal) && e.ToString().Contains(itemId, StringComparison.Ordinal);

    private static string?[] Ids(JsonElement screen) =>
        screen.GetProperty("items").EnumerateArray().Select(i => Text(i, "id")).ToArray();

    private static JsonElement Item(JsonElement screen, string id) =>
        Assert.Single(screen.GetProperty("items").EnumerateArray(), i => Text(i, "id") == id);

    private static string ProjectRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "iDriveSim.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException($"iDriveSim.sln nicht gefunden ab {AppContext.BaseDirectory}.");
    }

    private static string CreateTempDirectory(string root) =>
        Directory.CreateDirectory(Path.Combine(root, "TestResults", $"lab-menu-{Guid.NewGuid():N}")).FullName;

    private static Child Start(string root, string temp, string project, params string[] args)
    {
        var configuration = typeof(LabMenuProcessTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var dll = Path.Combine(root, "src", project, "bin", configuration, "net8.0", project + ".dll");
        Assert.True(File.Exists(dll), $"Fehlende Build-Abhängigkeit: {dll}");
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.Environment["IDRIVESIM_REAL_BT"] = "0";
        info.Environment["DOTNET_ENVIRONMENT"] = "Production";
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
        foreach (var name in new[] { "TMP", "TEMP", "TMPDIR" }) info.Environment[name] = temp;
        info.ArgumentList.Add(dll);
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return new Child(Process.Start(info) ?? throw new InvalidOperationException($"Start von {project} fehlgeschlagen."));
    }

    private sealed class Child : IAsyncDisposable
    {
        private readonly ConcurrentQueue<string> _lines = new();
        private readonly Process _process;
        private readonly Task<string> _errors;
        private readonly Task _capture;
        public string Stderr { get; private set; } = "";

        public Child(Process process)
        {
            _process = process;
            _errors = process.StandardError.ReadToEndAsync();
            _capture = Capture();
        }

        public string[] Activations() => _lines.Where(line => line.StartsWith("activate ", StringComparison.Ordinal)).ToArray();

        private async Task Capture()
        {
            while (await _process.StandardOutput.ReadLineAsync() is { } line) _lines.Enqueue(line);
        }

        public async Task<Uri> ListeningAddress()
        {
            const string prefix = "Now listening on: ";
            var watch = Stopwatch.StartNew();
            while (!_process.HasExited && watch.Elapsed < Timeout)
            {
                foreach (var line in _lines)
                {
                    var i = line.IndexOf(prefix, StringComparison.Ordinal);
                    if (i < 0) continue;
                    var uri = new Uri(line[(i + prefix.Length)..].Trim());
                    Assert.Equal("127.0.0.1", uri.Host);
                    Assert.InRange(uri.Port, 1, 65535);
                    return uri;
                }
                await Task.Delay(50);
            }
            var errors = _errors.IsCompletedSuccessfully ? await _errors : "";
            throw new TimeoutException($"Web-App meldet keinen Loopback-Port. {string.Join("\n", _lines)} {errors}");
        }

        public async Task<int> WaitAndDrain()
        {
            await _process.WaitForExitAsync().WaitAsync(Timeout);
            await Task.WhenAll(_capture, _errors).WaitAsync(Timeout);
            Stderr = await _errors;
            return _process.ExitCode;
        }

        public async Task KillAndDrain()
        {
            if (!_process.HasExited)
            {
                try { _process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (_process.HasExited) { }
            }
            await WaitAndDrain();
        }

        public async ValueTask DisposeAsync()
        {
            try { await KillAndDrain(); }
            finally { _process.Dispose(); }
        }
    }
}
