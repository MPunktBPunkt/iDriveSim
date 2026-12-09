using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class CaptureBridgeWriterTests : IDisposable
{
    private const string In = "phone-to-hu", Out = "hu-to-phone";
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"bridge-{Guid.NewGuid():N}")).FullName;
    private readonly string _a = Guid.NewGuid().ToString("N"), _b = Guid.NewGuid().ToString("N");
    private readonly DateTimeOffset _time = DateTimeOffset.UnixEpoch;
    private readonly List<CaptureEvent> _events = [];
    private readonly List<string> _gaps = [];
    private string Raw(string id, string direction) => Path.Combine(_dir, "raw", $"{id}.{direction}.bin");
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Budget_commits_even_a_partial_chunk_across_connections_and_never_resumes()
    {
        using var writer = new CaptureBridgeWriter(_dir, 5, _events.Add, _gaps.Add);
        writer.Data(_a, "lab-tcp", In, [0x12, 0x34], _time);
        writer.Data(_b, "bluez-bridge", Out, [0, 7], _time.AddSeconds(1));
        writer.End(_b, _time.AddSeconds(2));
        writer.Data(_a, "lab-tcp", In, [0x56, 0x78], _time.AddSeconds(3));
        writer.Data(_a, "lab-tcp", Out, [0xff], _time.AddSeconds(4));
        writer.Dispose();
        Assert.Single(_gaps);
        Assert.Equal(new byte[] { 0x12, 0x34, 0x56 }, File.ReadAllBytes(Raw(_a, In)));
        Assert.Equal(new byte[] { 0, 7 }, File.ReadAllBytes(Raw(_b, Out)));
        Assert.False(File.Exists(Raw(_a, Out)));
        Assert.Contains(_events, e => e.Name == "bridge_chunk" && e.Utc == _time.AddSeconds(3)
            && e.Reference == $"raw/{_a}.{In}.bin@2+1" && e.Origin == "bridge-wire/1:lab-tcp");
        Assert.Contains(_events, e => e.Name == "lost" && e.Reference == $"raw/{_a}.{In}.bin@0+3");
        Assert.DoesNotContain(_events, e => e.Name == "init");
    }

    [Fact]
    public void A_fragmented_frame_retains_first_byte_time_and_source()
    {
        using var writer = new CaptureBridgeWriter(_dir, 100, _events.Add, _gaps.Add);
        writer.Data(_a, "lab-tcp", In, [0x12, 0x34], _time);
        writer.Data(_a, "bluez-bridge", In, [0x56, 0x78], _time.AddSeconds(1));
        var frame = Assert.Single(_events, e => e.Name == "init");
        Assert.Equal("bridge-wire/1:lab-tcp", frame.Origin);
        Assert.Equal(_time, frame.Utc);
        Assert.Equal($"raw/{_a}.{In}.bin@0+4", frame.Reference);
        Assert.Contains(_events, e => e.Name == "bridge_chunk" && e.Origin == "bridge-wire/1:bluez-bridge");
        Assert.Empty(_gaps);
    }

    [Fact]
    public void Failed_chunk_index_is_rolled_back_and_failed_finish_still_releases_files()
    {
        int chunks = 0, gaps = 0;
        using var writer = new CaptureBridgeWriter(_dir, 100, e =>
        {
            if ((e.Name == "bridge_chunk" && ++chunks == 2) || e.Name == "lost")
                throw new IOException("test sink is full");
            _events.Add(e);
        }, _ => { gaps++; throw new IOException("test notification failed"); });
        writer.Data(_a, "lab-tcp", In, [0x12], _time);
        writer.Data(_a, "lab-tcp", In, [0x34], _time);
        writer.Data(_a, "lab-tcp", In, [0x56, 0x78], _time);
        writer.Dispose();
        writer.End(_a, _time);
        Assert.Equal(1, gaps);
        Assert.Equal(2, chunks);
        Assert.Single(_events, e => e.Name == "bridge_chunk");
        Assert.Equal(new byte[] { 0x12 }, File.ReadAllBytes(Raw(_a, In)));
        using var exclusive = File.Open(Raw(_a, In), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void Raw_open_failure_preserves_existing_file_and_other_direction_prefix()
    {
        using var writer = new CaptureBridgeWriter(_dir, 100, _events.Add, _gaps.Add);
        writer.Data(_a, "bluez-bridge", In, [1, 2], _time);
        File.WriteAllBytes(Raw(_a, Out), [0xee]);
        writer.Data(_a, "bluez-bridge", Out, [3, 4], _time);
        writer.Data(_a, "bluez-bridge", In, [5, 6], _time);
        writer.End(_a, _time);
        writer.Dispose();
        Assert.Single(_gaps);
        Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(Raw(_a, In)));
        Assert.Equal(new byte[] { 0xee }, File.ReadAllBytes(Raw(_a, Out)));
        Assert.DoesNotContain(_events, e => e.Direction == Out);
    }

    [Fact]
    public void Open_connection_limit_is_concurrent_not_lifetime()
    {
        using var writer = new CaptureBridgeWriter(_dir, 1000, _events.Add, _gaps.Add);
        for (int i = 0; i < 32; ++i)
        {
            var id = Guid.NewGuid().ToString("N");
            writer.Data(id, "lab-tcp", In, [1], _time);
            writer.End(id, _time);
        }
        Assert.Empty(_gaps);
        for (int i = 0; i < 32; ++i)
            writer.Data(Guid.NewGuid().ToString("N"), "lab-tcp", In, [1], _time);
        writer.Dispose();
        Assert.Single(_gaps);
        Assert.Equal(32 + 16, Directory.GetFiles(Path.Combine(_dir, "raw")).Length);
    }
}
