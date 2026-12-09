using System.Buffers.Binary;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class BridgeDecoderTests
{
    private const string P = "phone-to-hu", H = "hu-to-phone";
    private sealed class Wire
    {
        internal readonly List<CaptureEvent> Events = [];
        internal readonly BridgeDecoder Decoder;
        private readonly Dictionary<string, long> _offset = [];
        internal Wire() => Decoder = new("test", Events.Add);
        internal void Send(string dir, byte[] raw)
        {
            long offset = _offset.GetValueOrDefault(dir);
            foreach (var b in raw.Chunk(3))
            {
                Decoder.Feed(dir, b, offset, DateTimeOffset.UnixEpoch, dir == P ? "raw/p" : "raw/h");
                offset += b.Length;
            }
            _offset[dir] = offset;
        }
        internal void Data(string dir, ushort client, byte[] payload) =>
            Send(dir, new BclEncoder().Encode(BclCommand.Data, client, BclDestinations.Etch, payload));
    }

    private static byte[] Call(string method, long id, params (string Name, byte[] Value)[] fields) =>
        EtchCodec.EncodeTopStruct(EtchSdbm.BmwRemoting(method), fields.Select(f => (EtchSdbm.Hash(f.Name), f.Value))
            .Append((EtchHashes.MessageId, EtchCodec.EncodeIntValue(id, true))));
    private static byte[] Reply(string method, long to, params (string Name, byte[] Value)[] fields) =>
        Call("_result_" + method, 100, fields.Append(("_inReplyTo", EtchCodec.EncodeIntValue(to, true))).ToArray());

    [Fact]
    public void Reassembles_by_direction_and_channel_ignores_nested_magic_and_emits_exact_fragment_references()
    {
        var wire = new Wire();
        byte[] request = Call("sas_login", 42, ("data", EtchCodec.EncodeBytes(
            [.. "PRIVATE-SENTINEL"u8, .. BclConstants.InitMagic, .. Reply("sas_login", 999)])));
        wire.Data(P, 10, request[..3]);
        wire.Data(P, 11, Call("sas_login", 42));
        wire.Data(P, 10, request[3..]);
        wire.Data(H, 11, Reply("sas_login", 42, ("result", EtchCodec.EncodeBool(false))));
        wire.Data(H, 12, Reply("sas_login", 42));
        wire.Data(P, 10, Reply("sas_login", 42)); // same direction as request
        wire.Data(H, 10, Reply("sas_login", 42));
        wire.Decoder.Finish();
        var calls = wire.Events.Where(e => e.Name == "sas_login").ToList();
        Assert.Equal(2, calls.Count);
        Assert.StartsWith("raw/p@8+3;raw/p@", calls[1].Reference);
        Assert.Contains("channel=10:4004", calls[1].Detail);
        var responses = wire.Events.Where(e => e.Name == "_result_sas_login").ToList();
        Assert.Contains("request=raw/p@", responses[0].Detail); // matched but not the specified void result
        Assert.Equal(new[] { "unknown", "unknown", "unknown", "accepted" }, responses.Select(e => e.Detail.Split("verdict=")[1]));
        Assert.DoesNotContain(wire.Events, e => e.Name == "init" || e.Detail.Contains("PRIVATE") || e.Detail.Contains("999"));
        Assert.All(wire.Events, e => { Assert.Equal("test", e.Connection); Assert.NotNull(e.Reference); });
    }

    [Fact]
    public void Reset_ambiguous_ID_and_missing_result_do_not_generate_a_verdict()
    {
        var w = new Wire();
        var login = Call("sas_login", 1);
        w.Data(P, 10, [.. login, .. login]); // two envelopes in one PDU
        w.Data(H, 10, Reply("sas_login", 1));
        w.Send(P, BclConstants.InitMagic);
        w.Data(H, 10, Reply("sas_login", 1));
        w.Data(P, 10, login);
        w.Data(H, 10, Reply("sas_login", 1, ("identity", EtchCodec.EncodeString("PRIVATE"))));
        w.Data(P, 11, login[..6]); // incomplete Etch frame
        w.Send(H, [0, 2, 0]); // incomplete BCL header
        w.Decoder.Finish();
        int count = w.Events.Count;
        w.Decoder.Finish();
        Assert.Equal(count, w.Events.Count);
        Assert.DoesNotContain(w.Events, e => e.Detail.Contains("verdict=accepted") || e.Detail.Contains("PRIVATE"));
        Assert.Contains(w.Events, e => e.Layer == "etch" && e.Name == "lost" && e.Detail.Contains("incompleteBytes=6"));
        Assert.Contains(w.Events, e => e.Layer == "bcl" && e.Name == "lost" && e.Detail.Contains("incompleteBytes=3"));
    }

    [Fact]
    public void Gap_discards_untrusted_boundaries_but_keeps_opposite_half_framed()
    {
        var w = new Wire();
        byte[] response = new BclEncoder().Encode(BclCommand.Data, BclDestinations.Etch, 17, Reply("sas_login", 1));
        w.Data(P, 17, Call("sas_login", 1));
        w.Send(H, response[..6]); // other direction still receiving a BCL header
        w.Decoder.Feed(P, [0, 0, .. BclConstants.InitMagic], 999, DateTimeOffset.UnixEpoch, "raw/p");
        w.Send(H, response[6..]);
        w.Decoder.Finish();
        Assert.Contains(w.Events, e => e.Name == "lost" && e.Detail.Contains("noncontiguous-offset"));
        Assert.DoesNotContain(w.Events, e => e.Name == "init");
        var result = Assert.Single(w.Events, e => e.Name == "_result_sas_login");
        Assert.Contains("verdict=unknown", result.Detail);
        Assert.Equal($"raw/h@8+{response.Length - 8}", result.Reference);
    }

    [Fact]
    public void Reversed_channel_addresses_and_reused_ID_match_only_the_corresponding_method()
    {
        var w = new Wire();
        w.Data(P, 10, Call("sas_login", 7));
        w.Send(H, new BclEncoder().Encode(BclCommand.Data, BclDestinations.Etch, 10,
            Reply("rhmi_create", 7, ("result", EtchCodec.EncodeIntValue(23)))));
        w.Send(H, new BclEncoder().Encode(BclCommand.Data, BclDestinations.Etch, 10, Reply("sas_login", 7)));
        w.Decoder.Finish();
        Assert.Contains(w.Events, e => e.Name == "_result_rhmi_create" && e.Detail.Contains("correlation=unresolved"));
        Assert.Contains(w.Events, e => e.Name == "_result_sas_login" && e.Detail.Contains("verdict=accepted"));
    }

    [Fact]
    public void List_observations_follow_the_negotiated_handle_and_do_not_relabel_other_apps()
    {
        var w = new Wire();
        byte[] meta = [EtchCodec.TcCustom, .. EtchCodec.EncodeTopStruct(EtchSdbm.BmwRemoting("RHMIMetaData"),
            [(EtchSdbm.Hash("id"), EtchCodec.EncodeString(MusicRhmiSpine.MusicAppId))])[9..]];
        w.Data(P, 10, Call("rhmi_create", 11, ("metaData", meta)));
        w.Data(H, 10, Reply("rhmi_create", 11, ("result", EtchCodec.EncodeIntValue(71))));
        for (int i = 0; i < 3; i++)
            w.Data(P, 10, RhmiSetDataDecoder.EncodeRequest(71, 458, i < 2 ? "A" : "B", 12 + i));
        w.Data(H, 10, RhmiSetDataDecoder.EncodeRequest(71, 447, "OTHER-SIDE-TEXT", 15));
        w.Data(H, 10, Reply("rhmi_create", 999, ("result", EtchCodec.EncodeIntValue(71))));
        w.Data(P, 10, RhmiSetDataDecoder.EncodeRequest(71, 447, "STALE-TEXT", 16));
        w.Decoder.Finish();
        Assert.Equal(2, w.Events.Count(e => e.Name == "list_changed"));
        Assert.DoesNotContain(w.Events, e => e.Detail.Contains("OTHER-SIDE-TEXT") || e.Detail.Contains("STALE-TEXT"));
        Assert.Equal(2, w.Events.Count(e => e.Name == "rhmi_setData" && e.Detail.Contains("app=unresolved")));
    }

    [Fact]
    public void Limits_are_fail_closed_and_capabilities_come_from_the_actual_map()
    {
        var w = new Wire();
        byte[] oversized = [.. EtchCodec.Magic, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(oversized.AsSpan(4), uint.MaxValue);
        w.Data(P, 14, [.. oversized, .. Call("sas_login", 2)]);
        w.Data(P, 15, Call("rhmi_getCapabilities", 2));
        byte[] caps = Reply("rhmi_getCapabilities", 2, ("result", EtchCodec.EncodeStringMap(new Dictionary<string, string>
        {
            ["a"] = "PRIVATE", ["b"] = new string('z', 40)
        })));
        w.Data(H, 15, caps);
        w.Decoder.Finish();
        Assert.Contains(w.Events, e => e.Name == "lost" && e.Detail.Contains("body-limit"));
        Assert.DoesNotContain(w.Events, e => e.Name == "sas_login" || e.Detail.Contains("PRIVATE"));
        Assert.Contains(w.Events, e => e.Name == "_result_rhmi_getCapabilities" && e.Detail.Contains("entries=2") && e.Detail.Contains($"bytes={caps.Length}"));
    }
}
