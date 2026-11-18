using FluentAssertions;
using iDriveSim.Bcl;

namespace iDriveSim.Bcl.Tests;

public class BclFramerTests
{
    [Fact]
    public void Roundtrip_handshake_frame()
    {
        var enc = new BclEncoder();
        var hs = BclHandshakePayload.F20Measured();
        var bytes = enc.EncodeHandshake(hs);
        var dec = new BclDecoder();
        var frames = dec.Feed(bytes);
        frames.Should().HaveCount(1);
        frames[0].Command.Should().Be(BclCommand.Handshake);
        BclHandshakePayload.TryParse(frames[0].Payload, out var parsed, out _).Should().BeTrue();
        parsed!.Version.Should().Be(5);
        parsed.InstanceId.Should().Be(14);
        parsed.BufferSize.Should().Be(0x4000u);
    }

    [Fact]
    public void Detects_init_magic()
    {
        var dec = new BclDecoder();
        var feed = dec.FeedDetailed(BclConstants.InitMagic);
        feed.SessionInits.Should().Be(1);
        feed.Frames.Should().BeEmpty();
    }

    [Fact]
    public void Streaming_split_header()
    {
        var enc = new BclEncoder();
        var full = enc.EncodeHandshake(BclHandshakePayload.F20Measured());
        var dec = new BclDecoder();
        var part1 = dec.FeedDetailed(full.AsSpan(0, 3));
        part1.Incomplete.Should().BeTrue();
        var part2 = dec.FeedDetailed(full.AsSpan(3));
        part2.Frames.Should().HaveCount(1);
    }

    [Fact]
    public void Unknown_command_is_tagged()
    {
        var enc = new BclEncoder();
        var raw = enc.Encode((BclCommand)0x00AB, 0, 0, ReadOnlySpan<byte>.Empty);
        // force unknown by crafting manually — encoder accepts cast
        var dec = new BclDecoder();
        var feed = dec.FeedDetailed(raw);
        feed.Frames.Should().HaveCount(1);
        feed.Frames[0].Command.Should().Be(BclCommand.Unknown);
        feed.Unknowns.Should().HaveCount(1);
    }

    [Fact]
    public void Session_handler_answers_init_with_handshake()
    {
        var hu = new BclSessionHandler();
        hu.Ingest(BclConstants.InitMagic);
        hu.State.Should().Be(BclSessionState.WaitHandshake);
        var out1 = hu.DequeueOutbound();
        out1.Should().NotBeNull();
        var dec = new BclDecoder();
        var frames = dec.Feed(out1!);
        frames[0].Command.Should().Be(BclCommand.Handshake);
    }

    [Fact]
    public void DataAck_payload_is_u32_total_length()
    {
        var enc = new BclEncoder();
        var ack = enc.EncodeDataAck(8 + 4);
        var dec = new BclDecoder();
        var f = dec.Feed(ack).Single();
        f.Command.Should().Be(BclCommand.DataAck);
        f.Payload.Should().Equal(0x00, 0x00, 0x00, 0x0C);
    }
}
