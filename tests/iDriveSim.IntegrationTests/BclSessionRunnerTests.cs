using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using iDriveSim.Transport.InMemory;

namespace iDriveSim.IntegrationTests;

public class BclSessionRunnerTests
{
    [Fact]
    public async Task Runner_over_inmemory_pair()
    {
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using var _hu = hu;
        await using var _phone = phone;

        var runnerTask = new BclSessionRunner(new BclSessionRunnerOptions
        {
            ReadyTimeout = TimeSpan.FromSeconds(5),
            StopWhenActive = true
        }).RunAsync(hu, "inmemory");

        var enc = new BclEncoder();
        await phone.WriteAsync(enc.EncodeInitMagic());
        var buf = new byte[256];
        var n = await phone.ReadAsync(buf);
        n.Should().BeGreaterThan(0);
        await phone.WriteAsync(enc.EncodeHandshake(new BclHandshakePayload(5, 9, 0x4000,
            iDriveSim.Core.Evidence.EvidenceMetadata.Hypothesis("t", 0.5))));

        var result = await runnerTask;
        result.BclState.Should().Be(BclSessionState.Active);
        result.PeerHandshake!.InstanceId.Should().Be((ushort)9);
    }

    [Fact]
    public async Task Second_init_before_the_session_is_active_gets_a_fresh_handshake()
    {
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using var _hu = hu;
        await using var _phone = phone;
        var wire = new PhoneBridgeEpochStream(hu);
        var enc = new BclEncoder();
        var phoneHandshake = enc.EncodeHandshake(new BclHandshakePayload(
            5, 9, 0x4000, iDriveSim.Core.Evidence.EvidenceMetadata.Hypothesis("t", 0.5)));

        var first = new BclSessionRunner(new BclSessionRunnerOptions
        {
            ReadyTimeout = TimeSpan.FromSeconds(5),
            StopWhenActive = false
        }).RunAsync(wire, "inmemory");

        await phone.WriteAsync(enc.EncodeInitMagic());
        var firstReply = await ReadOne(phone);
        FrameCommand(firstReply).Should().Be(BclCommand.Handshake);

        await phone.WriteAsync(enc.EncodeInitMagic());
        var stalled = await first.WaitAsync(TimeSpan.FromSeconds(3));
        stalled.BclState.Should().Be(BclSessionState.WaitHandshake);
        stalled.BytesOut.Should().Be(firstReply.Length);
        wire.NextInitPending.Should().BeTrue();

        var second = new BclSessionRunner(new BclSessionRunnerOptions
        {
            ReadyTimeout = TimeSpan.FromSeconds(5),
            StopWhenActive = true
        }).RunAsync(wire, "inmemory");

        var secondReply = await ReadOne(phone);
        FrameCommand(secondReply).Should().Be(BclCommand.Handshake);
        await phone.WriteAsync(phoneHandshake);
        var recovered = await second.WaitAsync(TimeSpan.FromSeconds(3));
        recovered.BclState.Should().Be(BclSessionState.Active);
        recovered.PeerHandshake!.InstanceId.Should().Be((ushort)9);
    }

    [Fact]
    public async Task Skip_is_written_while_the_phone_read_is_still_blocked()
    {
        var (hu, phone) = InMemoryTransportConnection.CreatePair();
        await using var _hu = hu;
        await using var _phone = phone;
        BclSessionHandler? live = null;
        using var stop = new CancellationTokenSource();
        var runnerTask = new BclSessionRunner(new BclSessionRunnerOptions
        {
            ReadyTimeout = TimeSpan.FromSeconds(5),
            StopWhenActive = false,
            OnBclActive = session => live = session,
        }).RunAsync(hu, "inmemory", stop.Token);

        try
        {
            var enc = new BclEncoder();
            await phone.WriteAsync(enc.EncodeInitMagic());
            var buf = new byte[4096];
            (await phone.ReadAsync(buf)).Should().BeGreaterThan(0);
            await phone.WriteAsync(enc.EncodeHandshake(new BclHandshakePayload(
                5, 9, 0x4000, iDriveSim.Core.Evidence.EvidenceMetadata.Hypothesis("t", 0.5))));

            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (live is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            live.Should().NotBeNull();
            var create = EtchCodec.EncodeTopStruct(
                EtchHashes.AvCreate,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]);
            await phone.WriteAsync(enc.Encode(BclCommand.Data, 9, BclDestinations.Etch, create));

            deadline = DateTime.UtcNow.AddSeconds(2);
            while (live!.Etch?.Behavioral.AvHandle is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            live.Etch!.Behavioral.AvHandle.Should().Be(10);
            live.TrySendAvSkip(true).Should().BeTrue();

            var skip = EnumBytes(EtchHashes.AvEventSkipUp);
            var got = new List<byte>();
            using var readLimit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            while (!Contains(got, skip))
            {
                var n = await phone.ReadAsync(buf, readLimit.Token);
                n.Should().BeGreaterThan(0);
                got.AddRange(buf.AsSpan(0, n).ToArray());
            }
        }
        finally
        {
            stop.Cancel();
            await runnerTask;
        }
    }

    private static async Task<byte[]> ReadOne(InMemoryTransportConnection phone)
    {
        var buf = new byte[256];
        var n = await phone.ReadAsync(buf).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        n.Should().BeGreaterThan(0);
        return buf.AsSpan(0, n).ToArray();
    }

    private static BclCommand FrameCommand(byte[] frame) =>
        new BclDecoder().Feed(frame).Should().ContainSingle().Subject.Command;

    private static byte[] EnumBytes(uint memberHash)
    {
        var type = new byte[4];
        var field = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(type, EtchHashes.AvButtonEvent);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(field, memberHash);
        return [EtchCodec.TcCustom, EtchCodec.TcInt, ..type, 0x01, EtchCodec.TcInt, ..field, EtchCodec.TcBoolTrue, EtchCodec.TcNone];
    }

    private static bool Contains(List<byte> haystack, byte[] needle)
    {
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(haystack);
        for (var i = 0; i + needle.Length <= span.Length; i++)
        {
            if (span.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }
}
