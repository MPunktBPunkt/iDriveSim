using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class RhmiBehavioralSimulatorTests
{
    [Fact]
    public void Spotify_is_media_source_not_am_app()
    {
        var catalog = new AmAppCatalog();
        catalog.SeedB3FieldApps();
        catalog.Apps.Should().HaveCount(5);
        catalog.ContainsName("Spotify").Should().BeFalse();
        catalog.ContainsName("Screen Mirroring").Should().BeTrue();
    }

    [Fact]
    public void Handle_23_is_music_application()
    {
        var apps = new RhmiApplicationRegistry();
        apps.SeedB3FieldHandles();
        apps.IsMusicHandle(23).Should().BeTrue();
        apps.GetAppId(23).Should().Be(MusicRhmiSpine.MusicAppId);
        apps.IsMusicHandle(21).Should().BeFalse();
    }

    [Fact]
    public void Lab_stub_checkResource_stays_false_without_seed()
    {
        var stub = new EtchSasStub(
            challenge: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16],
            capabilitiesSource: RhmiCapabilitiesSource.LabStub);
        stub.Mode.Should().Be(SimulatorMode.LabStub);
        stub.CapabilitiesSource.Should().Be(RhmiCapabilitiesSource.LabStub);
        var replies = stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.RhmiCheckResource,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]));
        replies.Should().HaveCount(1);
        stub.RhmiCheckResourceFalse.Should().Be(1);
        stub.LastEvent.Should().Be("rhmi_check_resource_false");
    }
}
