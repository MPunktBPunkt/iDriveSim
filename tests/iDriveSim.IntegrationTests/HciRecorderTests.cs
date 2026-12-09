using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipelines;
using iDriveSim.Hosting.Capture;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.IntegrationTests;

public sealed class HciRecorderTests : IDisposable
{
    private const string Address = "CA:FE:00:00:00:17";
    private const ushort Index = 17;
    private const ulong Us = 1700000000000000;
    // Inside this test project's output directory; no system temp or SSH/BT access.
    private readonly string path = Path.Combine(AppContext.BaseDirectory, $"hci-{Guid.NewGuid():N}.btsnoop");
    private readonly BlueZHostOptions options = new() { AdapterAddress = Address, SshTarget = "local" };
    private readonly List<(string Code, string Text)> events = [];
    public void Dispose() => File.Delete(path);

    private static byte[] Hello()
    {
        byte[] b = new byte[33];
        b[0] = (byte)'H';
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(1), Index);
        Convert.FromHexString("CAFE00000017").CopyTo(b, 3);
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(9), Us);
        "btsnoop\0"u8.CopyTo(b.AsSpan(17));
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(25), 1);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(29), 2001);
        return b;
    }

    private static byte[] Record(ushort index = Index, ushort opcode = 3, byte[]? data = null)
    {
        data ??= "OPAQUE-TEST-DATA"u8.ToArray();
        var b = new byte[25 + data.Length];
        b[0] = (byte)'R';
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(1), (uint)data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(5), (uint)data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(9), ((uint)index << 16) | opcode);
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(17), Us + MonitorSnoopFile.UnixEpoch);
        data.CopyTo(b, 25);
        return b;
    }

    private static byte[] Marker(char tag, ulong us = Us)
    {
        byte[] b = new byte[9];
        b[0] = (byte)tag;
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(1), us);
        return b;
    }

    private sealed class Source(Stream output, Stream control) : IHciCaptureSource
    {
        public Stream Output => output;
        public Stream Control => control;
        public bool Disposed { get; private set; }
        public ValueTask DisposeAsync()
        {
            output.Dispose();
            control.Dispose();
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Fragments(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            base.ReadAsync(buffer[..Math.Min(3, buffer.Length)], token);
    }

    private async Task Run(Source source, CancellationTokenSource? stop = null, long maxBytes = 1_000_000,
        Action<string>? onStatus = null, int timeoutMs = 3000)
    {
        var t = TimeSpan.FromMilliseconds(timeoutMs);
        await HciRecorder.RecordAsync(options, path, maxBytes, (c, s) =>
        {
            events.Add((c, s));
            onStatus?.Invoke(c);
        }, stop?.Token ?? default, (_, _) => source, t, t, t);
    }

    private async Task Play(byte[] wire, long cap = 1_000_000)
    {
        var source = new Source(new Fragments(wire), new MemoryStream());
        await Run(source, maxBytes: cap);
        if (cap >= 16) Assert.True(source.Disposed);
        else await source.DisposeAsync(); // Rejected before acquiring a source.
        Assert.DoesNotContain(events, e => e.Text.Contains("OPAQUE") || e.Text.Contains("4F504151"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Graceful_stop_requires_control_ack_and_verifies_idle_or_active_file(bool active)
    {
        var hostOutput = new Pipe();
        var hostControl = new Pipe();
        var source = new Source(hostOutput.Reader.AsStream(), hostControl.Writer.AsStream());
        using var stop = new CancellationTokenSource();
        var capture = Run(source, stop, onStatus: c => { if (c == "recording") stop.Cancel(); });
        var writer = hostOutput.Writer.AsStream();
        byte[] hello = Hello(), record = Record();
        await writer.WriteAsync(hello);
        if (active) await writer.WriteAsync(record);
        await writer.WriteAsync(Marker('B'));
        var reader = hostControl.Reader.AsStream();
        var cmd = new byte[1];
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        do { await reader.ReadExactlyAsync(cmd, deadline.Token); } while (cmd[0] == 'K');
        Assert.Equal((byte)'Q', cmd[0]);
        await writer.WriteAsync(Marker('S', Us + 1_000_000));
        await capture;
        await reader.DisposeAsync();
        await writer.DisposeAsync();
        Assert.True(source.Disposed);
        Assert.Equal(new[] { "starting", "recording", "stopped" }, events.Select(e => e.Code));
        Assert.Contains("hci17", events[1].Text);
        Assert.Contains("±", events[1].Text);
        Assert.Contains("2023-11-14T22:13:21", events[^1].Text);
        Assert.Contains(active ? "1 vollständige" : "0 vollständige", events[^1].Text);
        Assert.Equal(active ? [.. hello[17..], .. record[1..]] : hello[17..], File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData((ushort)5, 65535)]
    [InlineData((ushort)19, 4096)]
    public async Task Large_hci_records_are_saved_byte_for_byte(ushort opcode, int size)
    {
        var data = new byte[size];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 0x1001); // ACL/ISO continuation
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), (ushort)(size - 4));
        for (int i = 4; i < size; i++) data[i] = (byte)(i % 251);
        byte[] hello = Hello(), record = Record(opcode: opcode, data: data);
        byte[] wire = [.. hello, .. record, .. Marker('S')];
        using var stop = new CancellationTokenSource();
        await Run(new Source(new MemoryStream(wire), new MemoryStream()), stop,
            onStatus: c => { if (c == "recording") stop.Cancel(); });
        Assert.Equal("stopped", events[^1].Code);
        Assert.Equal<byte>([.. hello[17..], .. record[1..]], File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(0)]   // protocol marker
    [InlineData(1)]   // addressless/global index (made 65535 below)
    [InlineData(5)]   // adapter identity
    [InlineData(20)]  // magic
    [InlineData(28)]  // version
    [InlineData(32)]  // link type
    public async Task Bad_handshake_never_creates_artifact(int offset)
    {
        var hello = Hello();
        if (offset == 1) hello[1] = hello[2] = 0xff; else hello[offset] ^= 0x7f;
        await Play(hello);
        Assert.Equal(new[] { "starting", "unavailable" }, events.Select(e => e.Code));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("global")]
    [InlineData("management")]
    [InlineData("huge")]
    [InlineData("truncated")]
    [InlineData("truncated-header")]
    [InlineData("snaplen")]
    [InlineData("drops")]
    [InlineData("timestamp")]
    [InlineData("lost")]
    [InlineData("unrequested-stop")]
    [InlineData("bad-tag")]
    public async Task Fault_preserves_only_the_verified_prefix(string fault)
    {
        byte[] bad = fault switch
        {
            "foreign" => Record(Index + 1),
            "global" => Record(ushort.MaxValue),
            "management" => Record(Index, 17),
            "truncated" => Record()[..^1],
            "truncated-header" => Record()[..20],
            "lost" => [],
            "unrequested-stop" => Marker('S'),
            "bad-tag" => [1],
            _ => Record()
        };
        if (fault == "huge") { bad[1] = bad[5] = 0xfe; }
        if (fault == "snaplen") bad[4]--;
        if (fault == "drops") bad[16] = 1;
        if (fault == "timestamp") Array.Clear(bad, 17, 8);
        var ok = Record();
        await Play([.. Hello(), .. ok, .. bad]);
        Assert.Equal("partial", events[^1].Code);
        Assert.Contains("Lücke", events[^1].Text);
        Assert.Equal<byte>([.. Hello()[17..], .. ok[1..]], File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(0, "unavailable", 0)]
    [InlineData(15, "unavailable", 0)]
    [InlineData(16, "partial", 16)]
    [InlineData(55, "partial", 16)]
    [InlineData(56, "partial", 56)]
    [InlineData(95, "partial", 56)]
    public async Task Cap_includes_all_headers_and_never_splits_a_record(int cap, string result, int size)
    {
        await Play([.. Hello(), .. Record(), .. Record()], cap);
        Assert.Equal(result, events[^1].Code);
        Assert.Equal(size, File.Exists(path) ? new FileInfo(path).Length : 0L);
    }

    [Theory]
    [InlineData(1, false, "eindeutig")]
    [InlineData(2, false, "belegt")]
    [InlineData(3, false, "nicht verfügbar")]
    [InlineData(4, true, "Index neu vergeben")]
    [InlineData(5, true, "Timeout")]
    [InlineData(6, true, "Monitordatagramm")]
    [InlineData(7, true, "verlorene")]
    [InlineData(8, true, "nicht vollständig")]
    [InlineData(9, false, "HCIGETDEVINFO")]
    [InlineData(10, false, "CAP_NET_RAW")]
    [InlineData(11, false, "Recordersperre")]
    public async Task Source_marks_errors_without_fabricating_packets(int error, bool started, string detail)
    {
        byte[] prefix = started ? Hello() : [];
        await Play([.. prefix, (byte)'E', (byte)error]);
        Assert.Equal(started ? "partial" : "unavailable", events[^1].Code);
        Assert.Contains(detail, events[^1].Text);
        Assert.Equal(started, File.Exists(path));
        if (started) Assert.Equal(16, new FileInfo(path).Length);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Stalled_start_heartbeat_or_stop_has_bounded_deadline(bool started, bool cancel)
    {
        var output = new Pipe();
        if (started) await output.Writer.WriteAsync(Hello());
        var source = new Source(output.Reader.AsStream(), new MemoryStream());
        using var stop = new CancellationTokenSource();
        await Run(source, stop, timeoutMs: 180, onStatus: c => { if (cancel && c == "recording") stop.Cancel(); })
            .WaitAsync(TimeSpan.FromSeconds(3));
        await output.Writer.CompleteAsync();
        Assert.Equal(started ? "partial" : "unavailable", events[^1].Code);
        Assert.Contains("Timeout", events[^1].Text);
        Assert.True(source.Disposed);
    }

    [Fact]
    public async Task Never_replaces_existing_evidence()
    {
        File.WriteAllBytes(path, [1, 2, 3]);
        await Play(Hello());
        Assert.Equal("unavailable", events[^1].Code);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unresponsive_or_noisy_real_child_is_reaped_without_exposing_its_output(bool flood)
    {
        int pid = -1;
        var shortTime = TimeSpan.FromMilliseconds(850);
        IHciCaptureSource Fixture(BlueZHostOptions _, string __)
        {
            var script = "import sys,threading\n" +
                (flood ? "sys.stderr.buffer.write(b'PRIVATE-FIXTURE'*8192)\nsys.stderr.buffer.flush()\n" : "") +
                "threading.Event().wait()";
            var args = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
            {
                ArgumentList = { "-I", "-B", "-u", "-c", script },
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, RedirectStandardInput = true
            };
            var child = Process.Start(args)!;
            pid = child.Id;
            return new HciCaptureProcess(child);
        }
        await HciRecorder.RecordAsync(options, path, 8192, (c, s) => events.Add((c, s)),
            default, Fixture, shortTime, shortTime, shortTime).WaitAsync(TimeSpan.FromSeconds(6));
        Assert.Equal("unavailable", events[^1].Code);
        Assert.DoesNotContain(events, e => e.Text.Contains("PRIVATE-FIXTURE"));
        Assert.False(File.Exists(path));
        try { using var child = Process.GetProcessById(pid); Assert.True(child.HasExited); }
        catch (ArgumentException) { /* PID no longer exists */ }
    }

    [Theory]
    [InlineData("local", true, "python3")]
    [InlineData("local://", true, "python3")]
    [InlineData("user@lab-host", false, "ssh")]
    [InlineData("localhost", true, "ssh")]
    public void Target_is_explicit_and_never_falls_back(string target, bool linux, string program)
    {
        var cmd = HciCaptureProcess.Command(target, Address, linux);
        Assert.Equal(program, cmd.FileName);
        Assert.False(cmd.UseShellExecute);
        Assert.True(cmd.RedirectStandardOutput && cmd.RedirectStandardError && cmd.RedirectStandardInput);
        if (program == "ssh")
        {
            Assert.Contains("StrictHostKeyChecking=yes", cmd.ArgumentList);
            Assert.Contains("BatchMode=yes", cmd.ArgumentList);
            Assert.Contains(target, cmd.ArgumentList);
        }
    }

    [Fact]
    public void Invalid_targets_fail_before_any_process_is_started()
    {
        Assert.Throws<PlatformNotSupportedException>(() => HciCaptureProcess.Command("local", Address, false));
        foreach (var t in new[] { "", "-oProxyCommand=foo", "a;test", "user@a\nb", "$(cmd)" })
            Assert.Throws<ArgumentException>(() => HciCaptureProcess.Command(t, Address, true));
    }
}
