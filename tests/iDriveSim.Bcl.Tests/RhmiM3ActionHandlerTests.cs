using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>M3 — <c>rhmi_addActionEventHandler</c> requires <c>actionId</c> on F20-shaped profiles.</summary>
public class RhmiM3ActionHandlerTests
{
    private static readonly byte[] FixedChallenge =
        [0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20];

    private const string Ident = "me.hufman.androidautoidrive.music.events";

    [Fact]
    public void F20_field_rejects_handler_without_actionId()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        stub.OnEtchData(10, Encode(MusicRhmiSpine.MusicHandle, Ident, msgId: 55));
        stub.RhmiAddActionEventHandlerRejected.Should().Be(1);
        stub.LastRhmiError.Should().Be("HU_EXCEPTION");
        stub.LastEvent.Should().Be("rhmi_add_action_handler_reject");
    }

    [Fact]
    public void F20_field_accepts_handler_with_actionId_minus_one()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        var replies = stub.OnEtchData(10, Encode(MusicRhmiSpine.MusicHandle, Ident, msgId: 55, actionId: -1));
        replies.Should().NotBeEmpty();
        stub.RhmiAddActionEventHandlerRejected.Should().Be(0);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultRhmiAddActionEventHandler);
    }

    [Fact]
    public void Lab_stub_accepts_handler_without_actionId_by_default()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: false);
        stub.StrictActionHandlers.Should().BeFalse();
        stub.OnEtchData(10, Encode(10, Ident, msgId: 3));
        stub.RhmiAddActionEventHandlerRejected.Should().Be(0);
    }

    [Fact]
    public void Lab_stub_strict_env_rejects_missing_actionId()
    {
        var prior = Environment.GetEnvironmentVariable(RhmiStrictHandlersOptions.Env);
        try
        {
            Environment.SetEnvironmentVariable(RhmiStrictHandlersOptions.Env, "1");
            var stub = new EtchSasStub(FixedChallenge, fieldProfile: false);
            stub.StrictActionHandlers.Should().BeTrue();
            stub.OnEtchData(10, Encode(10, Ident, msgId: 4));
            stub.RhmiAddActionEventHandlerRejected.Should().Be(1);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RhmiStrictHandlersOptions.Env, prior);
        }
    }

    [Fact]
    public void Idrivelab_IMAGEID_465_frame_decodes_and_accepts_on_f20_field()
    {
        // Same dimensions as idrivelab RhmiImageIdWireTest / RhmiCalls.rhmiSetDataImageId(99, 21, 465, 154).
        var wire = RhmiSetDataDecoder.EncodeImageIdRequest(21, 465, imageId: 154, msgId: 99);
        RhmiSetDataDecoder.TryDecode(wire)!.Kind.Should().Be(RhmiSetDataValueKind.ImageId);
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        stub.OnEtchData(10, wire);
        stub.RhmiSetDataRejected.Should().Be(0);
        stub.Behavioral.Music.ToolbarImageIds[465].Should().Be(154);
    }

    private static byte[] Encode(int handle, string ident, long msgId, int? actionId = null)
    {
        var fields = new List<(uint, byte[])>
        {
            (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
            (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
            (EtchHashes.Ident, EtchCodec.EncodeString(ident)),
        };
        if (actionId is int aid)
        {
            fields.Add((EtchHashes.ActionId, EtchCodec.EncodeIntValue(aid)));
        }

        return EtchCodec.EncodeTopStruct(EtchHashes.RhmiAddActionEventHandler, fields);
    }
}