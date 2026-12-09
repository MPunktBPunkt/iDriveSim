using System.Buffers.Binary;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class HciNativeLinkEvidenceTests
{
    [Fact]
    public void Pairing_status_uses_only_a_current_unique_acl_peer_on_the_same_adapter()
    {
        HciAnalyzerPackets decoder = new();
        List<CaptureEvent> log = [];
        long num = 0;
        byte[] peer = "SECRET"u8.ToArray();
        void Event(int adapter, byte[] bytes) => decoder.Read(new(DateTimeOffset.UnixEpoch, ++num, adapter, log.Add, false), 2001, 3, bytes);
        void Connect(int adapter, byte handle) => Event(adapter, [3, 11, 0, handle, 0, .. peer, 1, 0]);
        void Pair(int adapter, byte status) => Event(adapter, [0x36, 7, status, .. peer]);

        Connect(1, 5);
        Pair(2, 0);
        Assert.Null(log[^1].Connection);
        Pair(1, 5);
        Assert.Equal("hci_simple_pairing_complete", log[^1].Name);
        Assert.Equal("event=0x36 status=0x05 result=failure", log[^1].Detail);
        Assert.Equal("hci1/0x005", log[^1].Connection);
        Assert.Equal("packet:3", log[^1].Reference);
        Connect(1, 6);
        Pair(1, 0);
        Assert.Null(log[^1].Connection); // ambiguous, although the status itself is authoritative
        Event(1, [5, 4, 0, 5, 0, 0x13]);
        Assert.Equal("hci1/0x005", log[^1].Connection);
        Assert.EndsWith("reason=0x13", log[^1].Detail);
        Pair(1, 0);
        Assert.Equal("hci1/0x006", log[^1].Connection);
        Assert.Equal("event=0x36 status=0x00 result=success", log[^1].Detail);
        Event(1, [5, 4, 1, 6, 0, 0xff]);
        Assert.DoesNotContain("reason=", log[^1].Detail);
        Pair(1, 0);
        Assert.Equal("hci1/0x006", log[^1].Connection); // failed disconnection
        decoder.Clear();
        Pair(1, 0);
        Assert.Null(log[^1].Connection);
        Event(1, [0x36, 3, 0, 0, 0]);
        Assert.Equal("hci_event", log[^1].Name);
        Assert.Contains("fields=undecoded", log[^1].Detail);
        Event(1, [0x18, 23, .. peer, .. "secret-link-key!"u8, 0]);
        Assert.Equal("event=0x18", log[^1].Detail);
        Assert.All(log, e =>
        {
            Assert.DoesNotContain("secret", e.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Convert.ToHexString(peer), e.ToString(), StringComparison.OrdinalIgnoreCase);
        });
    }

    [Theory]
    [InlineData(2001)]
    [InlineData(1001)]
    [InlineData(1002)]
    public async Task Valid_empty_btsnoop_reports_zero_records_without_any_packet_event(int link)
    {
        string path = HciAnalysisTestPaths.ScratchFile();
        try
        {
            byte[] header = [.. "btsnoop\0"u8, 0, 0, 0, 1, 0, 0, 0, 0];
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), link);
            await File.WriteAllBytesAsync(path, header);
            List<CaptureEvent> events = [];
            var status = await HciAnalyzer.AnalyzeAsync(path, events.Add, default);
            Assert.StartsWith($"native-btsnoop/1 link={link} packets=0", status);
            Assert.Contains("0 records; header-only", status);
            Assert.Empty(events);
            await File.WriteAllBytesAsync(path, []);
            await Assert.ThrowsAsync<EndOfStreamException>(() => HciAnalyzer.AnalyzeAsync(path, events.Add, default));
        }
        finally { File.Delete(path); }
    }
}
