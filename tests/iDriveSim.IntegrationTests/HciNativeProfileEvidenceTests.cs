using System.Text;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class HciNativeProfileEvidenceTests
{
    private readonly HciProfileChannels channel = new();
    private readonly List<CaptureEvent> events = [];
    private long packet;

    public HciNativeProfileEvidenceTests()
    {
        Read(false, 1, [2, 1, 4, 0, 0x17, 0, 0x44, 0]);
        Read(true, 1, [3, 1, 8, 0, 0x47, 0, 0x44, 0, 0, 0, 0, 0]);
    }

    [Fact]
    public void Reads_only_whitelisted_text_from_an_entire_stable_response_on_its_channel()
    {
        byte[] response = Vendor(0x20, 12, [4, .. Attr(1, "Song \"A\""), .. Attr(2, "Artist"),
            .. Attr(3, ""), .. Attr(8, "opaque-cover-id")]);
        Assert.False(Read(true, 0x47, response)); // wrong direction for this destination CID
        Assert.True(Read(true, 0x44, response));
        var attributes = events.Where(x => x.Name == "avrcp_element_attribute").ToArray();
        Assert.Equal(3, attributes.Length);
        Assert.All(attributes, e =>
        {
            Assert.Equal("packet:4", e.Reference);
            Assert.Equal("hci2/0x081", e.Connection);
            Assert.Equal("phone-to-hu", e.Direction);
            Assert.Contains("label=3 cid=0x0044", e.Detail);
        });
        Assert.Contains("attribute=title charset=106 value=" + System.Text.Json.JsonSerializer.Serialize("Song \"A\""), attributes[0].Detail);
        Assert.Contains("attribute=artist charset=106 value=\"Artist\"", attributes[1].Detail);
        Assert.Contains("attribute=album charset=106 value=\"\"", attributes[2].Detail);
        Assert.DoesNotContain(events, e => e.Detail.Contains("opaque-cover-id"));
    }

    [Fact]
    public void Does_not_promote_partial_rejected_fragmented_or_unsupported_text_to_evidence()
    {
        var text = Attr(1, "must-never-appear");
        byte[] valid = Vendor(0x20, 12, [1, .. text]);
        foreach (var bad in new[]
        {
            Vendor(0x20, 12, [2, .. text]), Vendor(0x20, 12, [1, .. text, 0]),
            Vendor(0x20, 12, [2, .. text, .. text]), Vendor(0x20, 12, [1, .. Attr(1, "must-never-appear", 4)]),
            Vendor(0x20, 12, [1, .. Attr(1, new string('x', 257))]),
            Vendor(0x20, 12, [1, .. Attr(2, "\0must-never-appear")]),
            Vendor(0x20, 12, [1, 0, 0, 0, 3, 0, 106, 0, 2, 0xc3, 0x28]),
            Alter(valid, 10, 1), Alter(valid, 0, 0x36), Alter(valid, 12, 0),
            Alter(valid, 4, 0x49), Alter(valid, 0, 0x30), Alter(valid, 3, 15)
        })
            Assert.False(Read(true, 0x44, bad));
        Read(true, 0x44, Vendor(0x20, 10, [.. text])); // rejected; parameters are not attributes
        Assert.DoesNotContain(events, x => x.Name == "avrcp_element_attribute" || x.Detail.Contains("must-never-appear"));
        Assert.Contains(events, x => x.Detail.Contains("fields=undecoded"));
    }

    [Fact]
    public void Notification_identifies_event_and_avc_phase_but_never_its_track_uid()
    {
        Assert.True(Read(false, 0x47, Vendor(0x31, 3, [2, 0, 0, 0, 0], response: false)));
        Assert.True(Read(true, 0x44, Vendor(0x31, 15, [2, .. "12345678"u8])));
        Assert.True(Read(true, 0x44, Vendor(0x31, 13, [2, .. "87654321"u8])));
        Assert.False(Read(true, 0x44, Vendor(0x31, 13, [2, 0])));
        Assert.False(Read(true, 0x44, Vendor(0x31, 13, [8, 2, 1, 0])));
        var n = events.Where(e => e.Name == "avrcp_notification").ToArray();
        Assert.Collection(n,
            e => Assert.EndsWith("eventId=0x02 phase=register", e.Detail),
            e => Assert.EndsWith("eventId=0x02 phase=interim", e.Detail),
            e => Assert.EndsWith("eventId=0x02 phase=changed", e.Detail));
        Assert.DoesNotContain(events, x => x.Detail.Contains("12345678") || x.Detail.Contains("87654321"));
    }

    [Fact]
    public void Reassignment_of_one_cid_does_not_leave_the_old_reverse_avrcp_route_active()
    {
        Read(false, 1, [2, 9, 4, 0, 3, 0, 0x45, 0]);
        Read(true, 1, [3, 9, 8, 0, 0x47, 0, 0x45, 0, 0, 0, 0, 0]);
        Assert.False(Read(true, 0x44, Vendor(0x20, 12, [1, .. Attr(1, "stale")])));
        Assert.DoesNotContain(events, e => e.Name == "avrcp_element_attribute");
    }

    [Fact]
    public void Disconnect_echo_matches_direction_id_and_both_cids_even_when_cids_are_reused()
    {
        byte[] close = [6, 8, 4, 0, 0x44, 0, 0x47, 0];
        Read(true, 1, close);
        var frame = Vendor(0x20, 12, [1, .. Attr(1, "Track")]);
        Assert.False(Read(true, 0x44, frame));
        Read(false, 1, [2, 1, 4, 0, 0x17, 0, 0x44, 0]);
        Read(true, 1, [3, 1, 8, 0, 0x47, 0, 0x44, 0, 0, 0, 0, 0]);
        Read(false, 1, Alter(close, 0, 7));
        Assert.True(Read(true, 0x44, frame));
        var req = Assert.Single(events, e => e.Name == "l2cap_disconnect_request");
        var rsp = Assert.Single(events, e => e.Name == "l2cap_disconnect_response");
        Assert.EndsWith("dcid=0x0044 scid=0x0047", req.Detail);
        Assert.EndsWith("request=" + req.Reference, rsp.Detail);
        Assert.Equal("packet:7", rsp.Reference);
    }

    private bool Read(bool rx, int cid, byte[] payload) => channel.Read(
        new(DateTimeOffset.UnixEpoch, ++packet, 2, events.Add, true), 0x81, rx, cid, payload);

    private static byte[] Vendor(byte pdu, byte code, byte[] args, bool response = true) =>
        [(byte)(response ? 0x32 : 0x30), 0x11, 0x0e, code, 0x48, 0, 0, 0x19, 0x58, pdu, 0,
            (byte)(args.Length >> 8), (byte)args.Length, .. args];

    private static byte[] Attr(byte id, string text, byte charset = 106)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return [0, 0, 0, id, 0, charset, (byte)(bytes.Length >> 8), (byte)bytes.Length, .. bytes];
    }

    private static byte[] Alter(byte[] source, int index, byte value)
    {
        byte[] copy = [.. source];
        copy[index] = value;
        return copy;
    }
}
