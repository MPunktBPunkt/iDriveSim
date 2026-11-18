using FluentAssertions;
using iDriveSim.Bcl;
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
}
