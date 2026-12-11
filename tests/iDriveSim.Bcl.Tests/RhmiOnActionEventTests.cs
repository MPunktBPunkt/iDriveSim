using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class RhmiOnActionEventTests
{
    [Fact]
    public void Build_encodes_handle_action_and_optional_component()
    {
        var body = EtchSasStub.BuildRhmiOnActionEvent(23, MusicRhmiSpine.ActionRa, msgId: 99, componentId: 49);

        EtchCodec.TryExtractTypeHash(body).Should().Be(EtchHashes.RhmiOnActionEvent);
        EtchCodec.TryExtractMessageId(body).Should().Be(99);
        EtchCodec.TryExtractHandle(body).Should().Be(23);
        EtchCodec.TryExtractIntFieldPublic(body, EtchHashes.ActionId).Should().Be(MusicRhmiSpine.ActionRa);
        EtchCodec.TryExtractIntFieldPublic(body, EtchHashes.ComponentId).Should().Be(49);
    }

    [Fact]
    public void Hu_queues_action_after_phone_setData_on_handle()
    {
        var hu = new BclSessionHandler(etchStub: new EtchSasStub(f20MusicSpine: false));
        var setData = EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(23)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(444)),
                (EtchHashes.Value, EtchCodec.EncodeString("Spotify")),
            ]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, setData));
        hu.DrainOutbound();

        hu.TrySendRhmiOnActionEvent(23, MusicRhmiSpine.ActionRa, 49).Should().BeTrue();
        var frame = new BclDecoder().Feed(hu.DrainOutbound().Single()).Should().ContainSingle().Subject;
        frame.Command.Should().Be(BclCommand.Data);
        frame.Src.Should().Be(42);
        frame.Dest.Should().Be(BclDestinations.Etch);
        EtchCodec.TryExtractTypeHash(frame.Payload).Should().Be(EtchHashes.RhmiOnActionEvent);
    }

    [Fact]
    public void F20_spine_grants_av_connection_on_requestConnection()
    {
        var stub = new EtchSasStub(f20MusicSpine: true);
        var hu = new BclSessionHandler(etchStub: stub);
        var create = EtchCodec.EncodeTopStruct(
            EtchHashes.AvCreate,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, create));
        hu.DrainOutbound();

        var request = EtchCodec.EncodeTopStruct(
            EtchHashes.AvRequestConnection,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(2, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(10)),
            ]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, request));
        var decoder = new BclDecoder();
        var etchTypes = hu.DrainOutbound()
            .SelectMany(raw => decoder.Feed(raw))
            .Where(frame => frame.Command == BclCommand.Data && frame.Dest == BclDestinations.Etch)
            .Select(frame => EtchCodec.TryExtractTypeHash(frame.Payload))
            .ToList();
        etchTypes.Should().Contain(EtchHashes.AvConnectionGranted);
        stub.AvConnectionGrantsSent.Should().Be(1);
    }
}