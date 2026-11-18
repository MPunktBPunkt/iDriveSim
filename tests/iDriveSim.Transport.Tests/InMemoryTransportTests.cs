using FluentAssertions;
using iDriveSim.Transport.InMemory;

namespace iDriveSim.Transport.Tests;

public class InMemoryTransportTests
{
    [Fact]
    public async Task Pair_echoes_bytes()
    {
        var (a, b) = InMemoryTransportConnection.CreatePair();
        await using var _a = a;
        await using var _b = b;

        await a.WriteAsync(new byte[] { 1, 2, 3, 4 });
        var buf = new byte[8];
        var n = await b.ReadAsync(buf);
        n.Should().Be(4);
        buf.AsSpan(0, 4).ToArray().Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public async Task Read_can_split_chunks()
    {
        var (a, b) = InMemoryTransportConnection.CreatePair();
        await using var _a = a;
        await using var _b = b;

        await a.WriteAsync(new byte[] { 9, 8, 7 });
        var buf = new byte[2];
        (await b.ReadAsync(buf)).Should().Be(2);
        buf.Should().Equal(9, 8);
        (await b.ReadAsync(buf)).Should().Be(1);
        buf[0].Should().Be(7);
    }
}
