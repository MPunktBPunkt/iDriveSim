using System.Buffers.Binary;
using System.Text;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class HciAnalyzerTests
{
    [Fact]
    public async Task Reassembles_avrcp_release_and_does_not_render_command_arguments()
    {
        string path = HciAnalysisTestPaths.ScratchFile();
        try
        {
            using (var file = File.Create(path))
            {
                Header(file);
                Record(file, false, [1, 0x0b, 0x04, 22, .. "secret-passkey-123456!"u8]); // HCI Link Key Request Reply
                Record(file, true, Acl(1, [2, 1, 4, 0, 0x17, 0, 0x44, 0]));
                Record(file, false, Acl(1, [3, 1, 8, 0, 0x47, 0, 0x44, 0, 0, 0, 0, 0]));
                // AVCTP / AV/C PASS THROUGH. Last 3 bytes in a continuation on the same handle.
                Record(file, true, [2, 0x81, 0x20, 9, 0, 8, 0, 0x47, 0, 0, 0x11, 0x0e, 0, 0x48]);
                Record(file, true, [2, 0x81, 0x10, 3, 0, 0x7c, 0xcb, 0]);
                // Same bytes on the opposite leg but wrong destination CID must NOT be decoded as a key.
                Record(file, false, Acl(0x47, [0, 0x11, 0x0e, 0, 0x48, 0x7c, 0xcb, 0]));
            }
            var events = new List<CaptureEvent>();
            string status = await HciAnalyzer.AnalyzeAsync(path, events.Add, CancellationToken.None, localHeadUnit: true);
            Assert.StartsWith("native-btsnoop/1 link=1002", status);
            var key = Assert.Single(events, e => e.Name == "avrcp_media_key");
            Assert.Equal("phone-to-hu", key.Direction);
            Assert.Equal("packet:4", key.Reference);
            Assert.Contains("key=next", key.Detail);
            Assert.Contains("state=released", key.Detail);
            Assert.Contains(events, e => e.Name == "hci_acl" && e.Direction == "hu-to-phone");
            var command = Assert.Single(events, e => e.Name == "hci_command");
            Assert.Equal("internal", command.Direction);
            Assert.Equal("opcode=0x040b", command.Detail);
            string all = string.Join('\n', events.Select(e => e.ToString()));
            Assert.DoesNotContain("secret", all, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("123456", all);
            Assert.DoesNotContain(Convert.ToHexString(Encoding.ASCII.GetBytes("secret")), all, StringComparison.OrdinalIgnoreCase);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Validates_rtp_header_and_all_sbc_boundaries_before_claiming_codec()
    {
        string path = HciAnalysisTestPaths.ScratchFile();
        try
        {
            using (var f = File.Create(path))
            {
                Header(f);
                Record(f, true, Acl(1, [2, 1, 4, 0, 0x19, 0, 0x44, 0]));
                Record(f, false, Acl(1, [3, 1, 8, 0, 0x47, 0, 0x44, 0, 0, 0, 0, 0]));
                Record(f, true, Acl(0x47, [0x30, 6, 4]));
                Record(f, false, Acl(0x44, [0x32, 6]));
                Record(f, true, Acl(1, [2, 2, 4, 0, 0x19, 0, 0x45, 0]));
                Record(f, false, Acl(1, [3, 2, 8, 0, 0x49, 0, 0x45, 0, 0, 0, 0, 0]));
                // RTP v2 + padding + extension + 1 CSRC. The extension's size is in words.
                byte[] rtp = [0xb1, 127, 0, 2, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0];
                byte[] frame = [0x9c, 0, 2, 0, 0, 0, 0];
                Record(f, true, Acl(0x49, [.. rtp, 2, .. frame, .. frame, 0, 2]));
                Record(f, true, Acl(0x49, [.. rtp, 2, .. frame, .. frame, 99, 0, 2])); // unexpected tail
                Record(f, true, Acl(0x49, [.. rtp, 2, .. frame, 0x9c, 0, 2, 0, 0, 2])); // short last frame
                Record(f, true, Acl(0x49, [.. rtp, 2, .. frame, .. frame, 0, 0])); // invalid padding
                Record(f, true, Acl(1, [6, 3, 4, 0, 0x49, 0, 0x45, 0]));
                Record(f, true, Acl(0x49, [.. rtp, 2, .. frame, .. frame, 0, 2])); // no longer a media channel
            }
            var events = new List<CaptureEvent>();
            await HciAnalyzer.AnalyzeAsync(path, events.Add, default);
            var rtpEvents = events.Where(x => x.Name == "rtp_packet").ToArray();
            Assert.Equal(3, rtpEvents.Length);
            Assert.Equal(2, rtpEvents.Count(e => e.Detail.Contains("codec=unknown")));
            var sbc = events.Where(x => x.Name == "sbc_frame").ToArray();
            Assert.Equal(2, sbc.Length);
            Assert.All(sbc, e => Assert.Equal("packet:7", e.Reference));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Truncated_record_fails_and_cancelled_analysis_produces_no_events()
    {
        string path = HciAnalysisTestPaths.ScratchFile();
        try
        {
            using (var file = File.Create(path)) { Header(file); file.WriteByte(0); }
            var events = new List<CaptureEvent>();
            await Assert.ThrowsAsync<EndOfStreamException>(() => HciAnalyzer.AnalyzeAsync(path, events.Add, default));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HciAnalyzer.AnalyzeAsync(path, events.Add, new(true)));
            Assert.Empty(events);
        }
        finally { File.Delete(path); }
    }

    private static byte[] Acl(byte cid, byte[] payload) =>
        [2, 0x81, 0x20, (byte)(4 + payload.Length), 0, (byte)payload.Length, 0, cid, 0, .. payload];

    private static void Header(Stream f)
    {
        f.Write("btsnoop\0"u8);
        f.Write(new byte[] { 0, 0, 0, 1, 0, 0, 3, 0xea });
    }

    private static void Record(Stream f, bool rx, byte[] packet)
    {
        var header = new byte[24];
        BinaryPrimitives.WriteInt32BigEndian(header, packet.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), packet.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), rx ? 1 : 0);
        BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(16), 0x00dcddb30f2f8000L);
        f.Write(header);
        f.Write(packet);
    }
}
