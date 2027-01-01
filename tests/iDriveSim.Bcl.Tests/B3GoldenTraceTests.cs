using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>
/// Golden Trace regression against fixtures/b3_gateb_20261121.
/// TRACE / STATE / BEHAVIORAL modes — not raw byte replay.
/// </summary>
public class B3GoldenTraceTests
{
    [Fact]
    public void Fixture_root_resolves_and_session_expectation_loads()
    {
        var root = B3GoldenFixture.ResolveRoot();
        Directory.Exists(root).Should().BeTrue();
        var session = B3GoldenFixture.LoadSession(root);
        session.GateB.Should().Be("CLOSED");
        session.SasLoginAccepted.Should().BeTrue();
        session.RhmiHandleMusic.Should().Be(23);
        session.MusicAppId.Should().Be(MusicRhmiSpine.MusicAppId);
        session.MethodCounts!["rhmi_setData"].Should().Be(105);
        session.MethodCounts["rhmi_checkResource"].Should().Be(11);
        session.MethodCounts["rhmi_setResource"].Should().Be(0);
        session.MethodCounts["am_registerApp"].Should().Be(5);
    }

    [Fact]
    public void Music_description_fingerprint_matches_field_closed_digest()
    {
        var res = B3GoldenFixture.LoadResourceChecks();
        res.CheckResourceCount.Should().Be(11);
        res.CheckResourceAllTrue.Should().BeTrue();
        res.SetResourceCount.Should().Be(0);
        res.MusicDescription!.Md5.Should().Be(MusicRhmiSpine.DescriptionMd5Hex);
        res.MusicDescription.Sha256.Should().Be(MusicRhmiSpine.DescriptionSha256Hex);
        res.MusicDescription.SizeBytes.Should().Be(MusicRhmiSpine.DescriptionSizeBytes);
    }

    [Fact]
    public void State_replay_reconstructs_now_playing_spine_from_semantic_trace()
    {
        var sim = B3GoldenFixture.ReplaySemanticState();
        var expected = B3GoldenFixture.LoadMusicState();

        sim.SasLoginAccepted.Should().BeTrue();
        sim.MusicHandleCreated.Should().BeTrue();
        sim.Music.Source.Should().Be(expected.NowPlaying!.Source);
        sim.Music.Artist.Should().Be(expected.NowPlaying.Artist);
        sim.Music.Title.Should().Be(expected.NowPlaying.Title);
        sim.Music.HasMinimalNowPlayingSpine().Should().BeTrue();
        sim.AmApps.Apps.Should().HaveCount(5);
        sim.AmApps.ContainsName("Spotify").Should().BeFalse();
        expected.SpotifyIsAmApp.Should().BeFalse();
        sim.Resources.CheckTrue.Should().Be(1);
        sim.Resources.SetResourceSeen.Should().Be(0);
        sim.EventsSeen.Should().BeEquivalentTo(MusicRhmiSpine.MinimalEventIds);
        sim.ActionsSeen.Should().BeEquivalentTo(MusicRhmiSpine.MinimalActionIds);
    }

    [Fact]
    public void Behavioral_sim_does_not_auto_emit_660_661_on_setData()
    {
        var sim = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        sim.AcceptSasLogin();
        sim.Apps.Register(23, MusicRhmiSpine.MusicAppId);
        sim.ApplySetData(23, MusicRhmiSpine.ModelSource, "Spotify");
        sim.ApplySetData(23, MusicRhmiSpine.ModelArtist, "Halestorm, I Prevail");
        sim.ApplySetData(23, MusicRhmiSpine.ModelTitle, "can u see me in the dark?");

        sim.EventsSeen.Should().NotContain(MusicRhmiSpine.EventMultimediaInfo);
        sim.EventsSeen.Should().NotContain(MusicRhmiSpine.EventStatusbar);
        sim.BuildNowPlayingSetData().Select(x => x.ModelId)
            .Should().Contain(MusicRhmiSpine.MinimalModelIds);
    }

    [Fact]
    public void Resource_cache_hit_returns_true_without_setResource()
    {
        var stub = new EtchSasStub(
            challenge: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
            simulatorMode: SimulatorMode.BehavioralSim);
        stub.Behavioral.Resources.Lookup(MusicRhmiSpine.DescriptionMd5Hex)
            .Should().Be(RhmiResourceStatus.Available);

        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.RhmiCheckResource, 1));
        replies.Should().HaveCount(1);
        stub.RhmiCheckResourceTrue.Should().Be(1);
        stub.RhmiCheckResourceFalse.Should().Be(0);
        stub.LastEvent.Should().Be("rhmi_check_resource_true");
        stub.RhmiSetResourceSeen.Should().Be(0);
    }

    [Fact]
    public void Wire_setData_updates_music_state_on_handle_23()
    {
        var stub = new EtchSasStub(
            challenge: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
            simulatorMode: SimulatorMode.BehavioralSim);
        var req = RhmiSetDataDecoder.EncodeRequest(
            MusicRhmiSpine.MusicHandle,
            MusicRhmiSpine.ModelArtist,
            "Halestorm, I Prevail",
            msgId: 42);
        var decoded = RhmiSetDataDecoder.TryDecode(req);
        decoded.Should().NotBeNull();
        decoded!.Handle.Should().Be(23);
        decoded.ModelId.Should().Be(445);
        decoded.StringValue.Should().Be("Halestorm, I Prevail");

        stub.OnEtchData(10, req);
        stub.RhmiSetDataSeen.Should().Be(1);
        stub.Behavioral.Music.Artist.Should().Be("Halestorm, I Prevail");
    }

    [Fact]
    public void Field_hashes_for_setData_fields_match_wire()
    {
        EtchHashes.Handle.Should().Be(0xa29699edu);
        EtchHashes.ModelId.Should().Be(0x896fef7fu);
        EtchHashes.Value.Should().Be(0x38849bacu);
        EtchHashes.RhmiSetData.Should().Be(0x5485cd21u);
        EtchHashes.ActionId.Should().Be(0x235ca6d6u);
        EtchHashes.EventId.Should().Be(0x5de955f0u);
    }

    [Fact]
    public void Matches_b3_minimal_spine_after_full_semantic_replay()
    {
        var sim = B3GoldenFixture.ReplaySemanticState();
        // StateReplay folds semantic events (incl. AV layer) into behavioural planes.
        sim.MatchesB3MinimalSpine().Should().BeTrue();
        sim.MatchesMusicE2eContract().Should().BeTrue();
        sim.Audio.Should().Be(AudioPlaneStatus.Unknown);
    }

    private static byte[] MinimalRequest(uint typeHash, long msgId) =>
        EtchCodec.EncodeTopStruct(
            typeHash,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true))]);
}
