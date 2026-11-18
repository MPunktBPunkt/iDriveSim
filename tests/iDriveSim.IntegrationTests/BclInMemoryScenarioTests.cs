using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Core.State;
using iDriveSim.Hosting;

namespace iDriveSim.IntegrationTests;

public class BclInMemoryScenarioTests
{
    [Fact]
    public async Task Bcl_handshake_scenario_reaches_active()
    {
        var result = await new BclInMemoryScenario().RunAsync();
        result.BclState.Should().Be(BclSessionState.Active);
        result.FinalHuState.Should().Be(HuState.BclReady);
        result.PeerHandshake.Should().NotBeNull();
        result.OutboundChunks.Should().BeGreaterThan(0);
    }
}
