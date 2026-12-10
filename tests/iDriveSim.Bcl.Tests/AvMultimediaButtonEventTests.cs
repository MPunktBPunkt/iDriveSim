using System.Buffers.Binary;
using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class AvMultimediaButtonEventTests
{
    [Fact]
    public void Skip_up_names_the_enumerator_inside_a_custom_struct()
    {
        var packet = EtchSasStub.BuildMultimediaButtonEvent(15, EtchHashes.AvEventSkipUp, msgId: 7);
        var member = EnumValue(EtchHashes.AvEventSkipUp);

        EtchCodec.TryExtractTypeHash(packet).Should().Be(EtchHashes.AvMultimediaButtonEvent);
        EtchCodec.TryExtractMessageId(packet).Should().Be(7);
        EtchCodec.TryExtractHandle(packet).Should().Be(15);
        Contains(packet, member).Should().BeTrue();
        member[0].Should().Be(EtchCodec.TcCustom);
        Contains(packet, EnumValue(EtchHashes.AvEventSkipDown)).Should().BeFalse();
    }

    [Fact]
    public void Skip_down_uses_the_previous_track_enumerator()
    {
        var packet = EtchSasStub.BuildMultimediaButtonEvent(10, EtchHashes.AvEventSkipDown, msgId: 3);

        Contains(packet, EnumValue(EtchHashes.AvEventSkipDown)).Should().BeTrue();
        Contains(packet, EnumValue(EtchHashes.AvEventSkipUp)).Should().BeFalse();
    }

    [Fact]
    public void Skip_is_queued_on_the_av_client_and_nowhere_before_av_create()
    {
        var idle = new BclSessionHandler();
        idle.TrySendAvSkip(true).Should().BeFalse();
        idle.DrainOutbound().Should().BeEmpty();

        var hu = new BclSessionHandler();
        var create = EtchCodec.EncodeTopStruct(
            EtchHashes.AvCreate,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, create));
        hu.DrainOutbound();
        hu.Etch!.Behavioral.AvHandle.Should().Be(10);

        hu.TrySendAvSkip(false).Should().BeTrue();
        var frame = new BclDecoder().Feed(hu.DrainOutbound().Single()).Should().ContainSingle().Subject;
        frame.Command.Should().Be(BclCommand.Data);
        frame.Src.Should().Be(42);
        frame.Dest.Should().Be(BclDestinations.Etch);
        Contains(frame.Payload, EnumValue(EtchHashes.AvEventSkipDown)).Should().BeTrue();
    }

    [Fact]
    public void Button_result_is_observed_and_not_answered()
    {
        var hu = new BclSessionHandler();
        var result = EtchCodec.EncodeTopStruct(
            EtchHashes.ResultAvMultimediaButtonEvent,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(9, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(10, forceI64: true)),
            ]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, result));

        hu.Etch!.MultimediaButtonResults.Should().Be(1);
        hu.Etch.UnhandledSeen.Should().Be(0);
        var raw = hu.DrainOutbound().Should().ContainSingle().Subject;
        new BclDecoder().Feed(raw).Should().ContainSingle().Subject.Command.Should().Be(BclCommand.DataAck);
    }

    private static byte[] EnumValue(uint memberHash)
    {
        var type = new byte[4];
        var field = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(type, EtchHashes.AvButtonEvent);
        BinaryPrimitives.WriteUInt32BigEndian(field, memberHash);
        return [EtchCodec.TcCustom, EtchCodec.TcInt, .. type, 0x01, EtchCodec.TcInt, .. field, EtchCodec.TcBoolTrue, EtchCodec.TcNone];
    }

    private static bool Contains(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            if (haystack.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }
}
