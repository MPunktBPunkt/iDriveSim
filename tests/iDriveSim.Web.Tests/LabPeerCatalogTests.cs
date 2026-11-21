using FluentAssertions;
using iDriveSim.Core.Media;
using iDriveSim.Hosting;

namespace iDriveSim.Web.Tests;

public class LabPeerCatalogTests
{
    [Fact]
    public void MatchBdaddrFromDevicesList_finds_oneplus_by_name()
    {
        const string devices =
            """
            Device AA:BB:CC:DD:EE:01 PiDrive
            Device 11:22:33:44:55:66 OnePlus 12
            Device DE:AD:BE:EF:00:01 BT-Analyzer-Phone
            """;

        LabPeerCatalog.MatchBdaddrFromDevicesList(devices, "OnePlus")
            .Should().Be("11:22:33:44:55:66");
    }

    [Fact]
    public void ResolveConfiguredBdaddr_prefers_env_over_fixture()
    {
        var prev = Environment.GetEnvironmentVariable("IDRIVESIM_PEER_ONEPLUS");
        try
        {
            Environment.SetEnvironmentVariable("IDRIVESIM_PEER_ONEPLUS", "aa-bb-cc-dd-ee-ff");
            var catalog = new LabPeerCatalog(
            [
                new LabPeerEntry(
                    FakeMediaSourceProvider.OnePlus12Id,
                    "OnePlus 12",
                    "OnePlus",
                    "00:00:00:00:00:01",
                    "IDRIVESIM_PEER_ONEPLUS")
            ]);
            var entry = catalog.FindById(FakeMediaSourceProvider.OnePlus12Id)!;
            catalog.ResolveConfiguredBdaddr(entry).Should().Be("AA:BB:CC:DD:EE:FF");
        }
        finally
        {
            Environment.SetEnvironmentVariable("IDRIVESIM_PEER_ONEPLUS", prev);
        }
    }
}
