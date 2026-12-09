using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class HciAnalyzerTsharkTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Negotiates_registered_fields_and_never_asks_for_payload_or_key_material(bool supplement)
    {
        var events = new List<CaptureEvent>();
        string[] columns = ["frame.number", "frame.time_epoch", "frame.protocols", "hci_h4.direction",
            "bthci_acl.chandle", "btavdtp.signal_id", "rtp.seq", "sbc.bitpool"];
        string status = await HciAnalyzerTshark.ReadFieldsAsync("selected capture", events.Add, default, supplement,
            localHeadUnit: true, (args, accept) =>
        {
            if (args.SequenceEqual(new[] { "--version" })) accept("TShark (Wireshark) 4.4.0 (test double)");
            else if (args.SequenceEqual(new[] { "-G", "fields" }))
            {
                foreach (string field in columns.Concat(new[] { "bthci_evt.link_key", "rtp.payload", "_ws.col.Info" }))
                    accept($"F\tlabel\t{field}\tFT_UINT16");
            }
            else
            {
                Assert.Contains("-n", args);
                Assert.Contains("selected capture", args);
                var requested = args.Select((x, i) => (x, i)).Where(t => t.x == "-e").Select(t => args[t.i + 1]);
                Assert.Equal(columns, requested);
                // A registered field is not carte blanche to emit arbitrary strings.
                accept("27\t2.500001\tbluetooth:hci_h4:bthci_acl:btl2cap:btavdtp:bta2dp:rtp:sbc\t0x01\t0x81\t7\t48\tsecret");
                accept("28\t3\teth:ip:udp:rtp\t\t\t\t2\t");
            }
            return Task.CompletedTask;
        });
        Assert.Contains("TShark/4.4.0 bluetooth-packets=1", status);
        Assert.All(events, e =>
        {
            Assert.Equal("packet:27", e.Reference);
            Assert.Equal(DateTimeOffset.UnixEpoch.AddTicks(25_000_010), e.Utc);
            Assert.Equal("phone-to-hu", e.Direction);
            Assert.DoesNotContain("secret", e.Detail);
        });
        if (supplement) Assert.Equal("tshark_profile_fields", Assert.Single(events).Name);
        else Assert.Contains(events, e => e.Name == "rtp_packet" && e.Detail.Contains("rtp.seq=48"));
    }
}
