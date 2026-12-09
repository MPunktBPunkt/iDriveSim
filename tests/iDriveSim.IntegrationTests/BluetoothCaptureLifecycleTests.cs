using System.Text.Json;
using iDriveSim.Hosting;
using iDriveSim.Hosting.Capture;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.InMemory;

namespace iDriveSim.IntegrationTests;

public sealed class BluetoothCaptureLifecycleTests : IAsyncLifetime
{
    private const string In = "phone-to-hu", Out = "hu-to-phone";
    private static readonly byte[] Init = [0x12, 0x34, 0x56, 0x78];
    // Independent wire fixtures: BCL OPEN (1 -> 4004) and ACK (4004 -> 1), no payload.
    private static readonly byte[] Open = [0, 1, 0, 1, 0x0f, 0xa4, 0, 0];
    private static readonly byte[] Ack = [0, 7, 0x0f, 0xa4, 0, 1, 0, 0];
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string sandbox;
    private BluetoothCapture? service;

    public BluetoothCaptureLifecycleTests()
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "iDriveSim.sln"))) repo = repo.Parent;
        if (repo == null) throw new DirectoryNotFoundException("Cannot locate iDriveSim.sln for workspace TestResults.");
        sandbox = Path.Combine(repo.FullName, "TestResults", $"bluetooth-capture-{Guid.NewGuid():N}");
    }

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(sandbox);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (service?.Status.State is "recording" or "stopping")
                await service.StopAsync().WaitAsync(Deadline);
        }
        finally { Directory.Delete(sandbox, recursive: true); }
    }

    [Fact]
    public async Task Concurrent_start_and_stop_without_a_phone_finalize_one_run_and_allow_a_fresh_one()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false);
        Assert.Equal("idle", (await capture.StopAsync()).State);
        Assert.Empty(capture.Recent());
        Assert.Null(capture.Report());
        Assert.False(capture.Mark("before start"));

        var starts = await Concurrently(() => capture.StartAsync());
        Assert.All(starts, s => Assert.Equal("recording", s.State));
        var runId = Assert.Single(starts.Select(s => s.RunId).Distinct());
        Assert.False(string.IsNullOrWhiteSpace(runId));
        const string label = "no phone connected";
        Assert.True(capture.Mark(label));
        using (var deadline = new CancellationTokenSource(Deadline))
        using (var tick = new PeriodicTimer(TimeSpan.FromMilliseconds(20)))
            while (!capture.Recent().Any(e => IsMarker(e, label)))
                await tick.WaitForNextTickAsync(deadline.Token);
        Assert.Contains(capture.Recent(), e => IsMarker(e, label));

        var stops = await Concurrently(() => capture.StopAsync());
        var directory = Path.Combine(sandbox, runId!);
        Assert.All(stops, s =>
        {
            Assert.Equal(runId, s.RunId);
            Assert.Equal("partial", s.State);
            Assert.Equal(directory, s.Directory);
        });
        Assert.Equal(directory, Assert.Single(Directory.GetDirectories(sandbox)));
        Assert.False(capture.Mark("after stop"));
        Assert.Single(Events(directory), e => IsMarker(e, label));
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "manifest.json")));
        Assert.Equal(JsonValueKind.Object, manifest.RootElement.ValueKind);
        var report = File.ReadAllText(Path.Combine(directory, "diagnose.md"));
        Assert.False(string.IsNullOrWhiteSpace(report));
        Assert.Equal(report, capture.Report());

        var second = await capture.StartAsync();
        Assert.NotEqual(runId, second.RunId);
        Assert.DoesNotContain(capture.Recent(), e => IsMarker(e, label));
        Assert.True(capture.Mark("second run"));
        var final = await capture.StopAsync();
        Assert.Equal("partial", final.State);
        Assert.Equal(Path.Combine(sandbox, second.RunId!), final.Directory);
        Assert.Contains(Events(final.Directory!), e => IsMarker(e, "second run"));
        Assert.DoesNotContain(Events(final.Directory!), e => IsMarker(e, label));
        Assert.DoesNotContain(Events(directory), e => IsMarker(e, "second run"));
    }

    [Fact]
    public async Task Reconnect_keeps_both_directions_byte_exact_and_restarts_frame_offsets()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false);
        await capture.StartAsync();
        // Leave an unfinished header on the first connection. It must not prefix the next OPEN.
        byte[] firstIn = [.. Init, .. Open, 0, 1], firstOut = [.. Ack, .. Open];
        await Exchange(capture, "lab-tcp", firstIn, firstOut);
        await Exchange(capture, "bluez-bridge", Open, Ack);

        var directory = (await capture.StopAsync()).Directory!;
        var events = Events(directory);
        var inbound = RawFiles(directory, In);
        Assert.Equal(2, inbound.Length);
        Assert.Equal(2, RawFiles(directory, Out).Length);

        void CheckConnection(byte[] received, byte[] sent, string origin, int openOffset)
        {
            string input = Assert.Single(inbound, file => File.ReadAllBytes(file).SequenceEqual(received));
            string id = Path.GetFileName(input).Split('.')[0];
            Assert.True(Guid.TryParse(id, out _), $"Expected a connection GUID in {input}");
            string output = Path.Combine(directory, "raw", $"{id}.{Out}.bin");
            Assert.Equal(sent, File.ReadAllBytes(output));
            AssertFrame(events, input, In, origin, openOffset, Open.Length);
            AssertFrame(events, output, Out, origin, 0, Ack.Length);
        }

        CheckConnection(firstIn, firstOut, "lab-tcp", Init.Length);
        CheckConnection(Open, Ack, "bluez-bridge", 0);
    }

    [Fact]
    public async Task Stop_with_a_pending_read_leaves_the_link_usable_and_the_finished_run_unchanged()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false);
        await capture.StartAsync();
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using var peer = phone;
        await using var tap = capture.Tap(hu, "lab-tcp");
        await Transfer(peer, tap, Open);
        using var deadline = new CancellationTokenSource(Deadline);
        var next = new byte[Init.Length];
        var pending = tap.ReadAsync(next, deadline.Token).AsTask();
        Assert.False(pending.IsCompleted);

        var stopped = await capture.StopAsync().WaitAsync(deadline.Token);
        Assert.Equal("partial", stopped.State);
        await peer.WriteAsync(Init, deadline.Token);
        Assert.Equal(Init.Length, await pending.WaitAsync(deadline.Token));
        Assert.Equal(Init, next);
        await Transfer(tap, peer, Ack);
        Assert.Equal(Open, File.ReadAllBytes(Assert.Single(RawFiles(stopped.Directory!, In))));
        Assert.All(RawFiles(stopped.Directory!, Out), file => Assert.Empty(File.ReadAllBytes(file)));
    }

    [Fact]
    public async Task A_session_timeout_does_not_end_capture_or_discard_bytes_already_received()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false);
        await capture.StartAsync();
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using (phone)
        await using (var tap = capture.Tap(hu, "lab-tcp"))
        {
            await phone.WriteAsync(Open.AsMemory(0, 2));
            var runner = new BclSessionRunner(new() { ReadyTimeout = TimeSpan.FromMilliseconds(500) });
            var session = await runner.RunAsync(tap, "lab-tcp").WaitAsync(Deadline);
            Assert.Contains("timeout", session.Error);
            Assert.Equal(2, session.BytesIn);
        }
        Assert.Equal("recording", capture.Status.State);
        Assert.True(capture.Mark("after session timeout"));
        var final = await capture.StopAsync().WaitAsync(Deadline);
        Assert.Equal("partial", final.State);
        Assert.Equal(Open[..2], File.ReadAllBytes(Assert.Single(RawFiles(final.Directory!, In))));
        Assert.Contains(Events(final.Directory!), e => IsMarker(e, "after session timeout"));
    }

    [Fact]
    public async Task A_positive_raw_limit_bounds_the_artifact_without_truncating_phone_traffic()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false, maxRawBytes: Open.Length);
        await capture.StartAsync();
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using (phone)
        await using (var tap = capture.Tap(hu, "bluez-bridge"))
        {
            await Transfer(phone, tap, Open);
            await Transfer(phone, tap, Init);
            await Transfer(tap, phone, Ack);
        }
        var final = await capture.StopAsync();
        Assert.Equal("partial", final.State);
        Assert.True(final.Dropped > 0 || final.Bridge == "partial", "The raw data loss must be visible.");
        Assert.Equal(Open, File.ReadAllBytes(Assert.Single(RawFiles(final.Directory!, In))));
    }

    [Fact]
    public async Task An_output_root_that_is_a_file_is_not_overwritten_and_can_be_repaired()
    {
        var root = Path.Combine(sandbox, "output");
        File.WriteAllText(root, "keep this file");
        var capture = service = new BluetoothCapture(root, realBluetooth: false);
        await capture.StartAsync();
        await Exchange(capture, "lab-tcp", Open, Ack);
        var failed = await capture.StopAsync();
        Assert.Equal("partial", failed.State);
        Assert.False(string.IsNullOrWhiteSpace(failed.Issue));
        Assert.Equal("keep this file", File.ReadAllText(root));

        File.Delete(root);
        Directory.CreateDirectory(root);
        Assert.Equal("recording", (await capture.StartAsync()).State);
        Assert.True(capture.Mark("output restored"));
        var recovered = await capture.StopAsync();
        Assert.Equal(Path.Combine(root, recovered.RunId!), recovered.Directory);
        Assert.Contains(Events(recovered.Directory!), e => IsMarker(e, "output restored"));
    }

    [Theory]
    [InlineData("wwwroot")]
    [InlineData("custom-static-assets")]
    public async Task Private_capture_cannot_write_into_static_content(string staticFolder)
    {
        string webRoot = Path.Combine(sandbox, staticFolder);
        var capture = service = new BluetoothCapture(Path.Combine(webRoot, "nested"), false, webRoot: webRoot);
        Assert.Equal("partial", (await capture.StartAsync()).State);
        Assert.False(Directory.Exists(webRoot));
    }

    [Fact]
    public async Task A_tap_already_connected_when_capture_starts_needs_no_reconnect()
    {
        var capture = service = new BluetoothCapture(sandbox, realBluetooth: false);
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using var peer = phone;
        await using var tap = capture.Tap(hu, "lab-tcp");
        await Transfer(peer, tap, Init);
        await capture.StartAsync();
        await Transfer(peer, tap, Open);
        await Transfer(tap, peer, Ack);
        var directory = (await capture.StopAsync()).Directory!;
        Assert.Equal(Open, File.ReadAllBytes(Assert.Single(RawFiles(directory, In))));
        Assert.Equal(Ack, File.ReadAllBytes(Assert.Single(RawFiles(directory, Out))));
        Assert.DoesNotContain(Events(directory), e => e.Reference == null && e.Name == "hci_connection_complete");
    }

    private static async Task<T[]> Concurrently<T>(Func<Task<T>> action)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = Enumerable.Range(0, 4).Select(async _ =>
        {
            await gate.Task.ConfigureAwait(false);
            return await action();
        }).ToArray();
        gate.SetResult();
        return await Task.WhenAll(requests).WaitAsync(Deadline);
    }

    private static async Task Exchange(BluetoothCapture capture, string origin, byte[] inbound, byte[] outbound)
    {
        // Deliberately reuse the transport name, just as a TCP relay can do after reconnect.
        var (hu, phone) = InMemoryTransportConnection.CreatePair("same-endpoint");
        await using var peer = phone;
        await using var tap = capture.Tap(hu, origin);
        await Transfer(peer, tap, inbound);
        await Transfer(tap, peer, outbound[..3]);
        await Transfer(tap, peer, outbound[3..]);
    }

    private static async Task Transfer(ITransportConnection from, ITransportConnection to, byte[] data)
    {
        using var deadline = new CancellationTokenSource(Deadline);
        await from.WriteAsync(data, deadline.Token);
        var actual = new byte[data.Length];
        for (int pos = 0; pos < data.Length;)
        {
            int n = await to.ReadAsync(actual.AsMemory(pos, Math.Min(3, data.Length - pos)), deadline.Token);
            Assert.True(n > 0, "Unexpected end of the simulated byte stream.");
            pos += n;
        }
        Assert.Equal(data, actual);
    }

    private static string[] RawFiles(string directory, string direction) =>
        Directory.GetFiles(Path.Combine(directory, "raw"), $"*.{direction}.bin");

    private static CaptureEvent[] Events(string directory) =>
        File.ReadLines(Path.Combine(directory, "events.jsonl"))
            .Select(line => JsonSerializer.Deserialize<CaptureEvent>(line, Json)!).ToArray();

    private static bool IsMarker(CaptureEvent e, string label) =>
        e.Direction == "internal" && (e.Name == label || e.Detail?.Contains(label, StringComparison.Ordinal) == true);

    private static void AssertFrame(CaptureEvent[] events, string file, string direction, string origin,
        int offset, int length)
    {
        string reference = $"raw/{Path.GetFileName(file)}@{offset}+{length}";
        // Decoders may identify themselves as the event origin. The physical source can
        // instead be attributed by a connection event shared with this frame.
        Assert.Contains(events, frame => frame.Direction == direction && frame.Reference == reference &&
            (frame.Origin?.Contains(origin, StringComparison.Ordinal) == true ||
             (!string.IsNullOrEmpty(frame.Connection) && events.Any(e => e.Connection == frame.Connection &&
                 (e.Origin?.Contains(origin, StringComparison.Ordinal) == true ||
                  e.Detail?.Contains(origin, StringComparison.Ordinal) == true)))));
    }
}
