using FluentAssertions;
using iDriveSim.Transport.Replay;

namespace iDriveSim.Transport.Tests;

public class ReplayTransportTests
{
    [Fact]
    public async Task Replay_reads_inbound_packets()
    {
        var script = new ReplayScript
        {
            Name = "t",
            Packets =
            {
                new ReplayPacket(0, "in", "12345678"),
                new ReplayPacket(1, "out", "00"),
                new ReplayPacket(2, "in", "AABB")
            }
        };
        await using var conn = new ReplayTransportConnection(script);
        var buf = new byte[16];
        var n1 = await conn.ReadAsync(buf);
        n1.Should().Be(4);
        buf.AsSpan(0, 4).ToArray().Should().Equal(0x12, 0x34, 0x56, 0x78);
        var n2 = await conn.ReadAsync(buf);
        n2.Should().Be(2);
        buf.AsSpan(0, 2).ToArray().Should().Equal(0xAA, 0xBB);
        (await conn.ReadAsync(buf)).Should().Be(0);
    }
}
