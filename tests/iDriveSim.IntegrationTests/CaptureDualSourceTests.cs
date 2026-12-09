using System.Security.Cryptography;
using System.Text.Json;
using iDriveSim.Hosting.Capture;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.IntegrationTests;

public sealed class CaptureDualSourceTests
{
    [Fact]
    public async Task Both_confirmed_sources_survive_stop_analysis_and_are_inventoried()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, $"dual-source-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "raw"));
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Synthetic Linux monitor record: adapter 2, HCI event, disconnect handle 1 / reason 0x13.
        byte[] trace = Convert.FromHexString("6274736e6f6f700000000001000007d1" +
            "0000000600000006000200030000000000dcddb30f2f8000" + "050400010013");
        async Task Source(BlueZHostOptions _, string path, long limit, Action<string, string> publish, CancellationToken stop)
        {
            await File.WriteAllBytesAsync(path, trace);
            publish("recording", "synthetic test source");
            ready.SetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            publish("stopped", "synthetic test stop");
        }

        try
        {
            var run = new CaptureRun("test-run", directory, true, new(), 65536, 65536, Source);
            CaptureStatus final;
            try
            {
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
                using var start = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json")));
                Assert.False(start.RootElement.GetProperty("finalized").GetBoolean());
                run.Bytes(Guid.NewGuid().ToString("N"), "lab-tcp", "phone-to-hu", new byte[] { 0x12, 0x34, 0x56, 0x78 });
            }
            finally
            {
                run.Seal();
                final = await run.FinalizeAsync();
            }
            Assert.Equal(("complete", "stopped", "stopped"), (final.State, final.Hci, final.Bridge));
            Assert.Contains(run.Recent(), e => e.Name == "hci_disconnection_complete" && e.Reference == "packet:1" && e.Detail.Contains("reason=0x13"));
            Assert.Contains(run.Recent(), e => e.Name == "bridge_chunk" && e.Reference!.EndsWith("@0+4"));
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json")));
            var artifacts = manifest.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
            Assert.Equal(4, artifacts.Length);
            foreach (var item in artifacts)
            {
                var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, item.GetProperty("path").GetString()!));
                Assert.Equal(bytes.Length, item.GetProperty("bytes").GetInt64());
                Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), item.GetProperty("sha256").GetString());
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
