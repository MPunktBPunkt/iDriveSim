using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class BclSessionHandlerStrictTests
{
    [Fact]
    public void Strict_mode_rejects_etch_data_without_peer_handshake()
    {
        var hu = new BclSessionHandler(requirePeerBclEtch: true, enableEtchStub: true);
        hu.Ingest([0x12, 0x34, 0x56, 0x78]);
        var enc = new BclEncoder();
        var etchBody = EtchCodec.EncodeTopStruct(
            EtchHashes.SasLogout,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]);
        var data = enc.Encode(BclCommand.Data, 10, BclDestinations.Etch, etchBody);
        hu.Ingest(data);
        hu.EtchRepliesSent.Should().Be(0);
        hu.LastTransportEvent.Should().Be("etch_rejected_no_peer_handshake");
    }

    [Fact]
    public void Strict_mode_accepts_etch_after_handshake_and_open()
    {
        var hu = new BclSessionHandler(requirePeerBclEtch: true, enableEtchStub: true);
        hu.Ingest([0x12, 0x34, 0x56, 0x78]);
        var enc = new BclEncoder();
        hu.Ingest(enc.EncodeHandshake(BclHandshakePayload.F20Measured()));
        hu.Ingest(enc.Encode(BclCommand.Open, 10, BclDestinations.Etch, ReadOnlySpan<byte>.Empty));
        var body = EtchCodec.EncodeTopStruct(
            EtchHashes.VerGetVersion,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(2, forceI64: true))]);
        hu.Ingest(enc.Encode(BclCommand.Data, 10, BclDestinations.Etch, body));
        hu.EtchRepliesSent.Should().BeGreaterThan(0);
    }
}