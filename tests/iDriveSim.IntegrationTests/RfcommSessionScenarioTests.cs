using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Core.State;
using iDriveSim.Hosting;

namespace iDriveSim.IntegrationTests;

public class RfcommSessionScenarioTests
{
    [Fact]
    public async Task Loopback_rfcomm_session_reaches_active()
    {
        var result = await new RfcommSessionScenario().RunLoopbackAsync();
        result.Error.Should().BeNull();
        result.BclState.Should().Be(BclSessionState.Active);
        result.FinalHuState.Should().Be(HuState.BclReady);
        result.BytesIn.Should().BeGreaterThan(0);
        result.BytesOut.Should().BeGreaterThan(0);
        result.PeerHandshake.Should().NotBeNull();
        result.PeerHandshake!.InstanceId.Should().Be((ushort)1);
        result.Traces.Should().NotBeEmpty();
    }
}
