using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>
/// Music E2E Behavioral State Machine v1 — AUTH / RHMI-MUSIC / AV / PLAY / AUDIO UNKNOWN.
/// </summary>
public class MusicE2eBehavioralTests
{
    [Fact]
    public void Golden_replay_reaches_audio_unknown_without_claiming_sound()
    {
        var sim = B3GoldenFixture.ReplaySemanticState();

        sim.MatchesB3MinimalSpine().Should().BeTrue();
        sim.MatchesMusicE2eContract().Should().BeTrue();
        sim.Phase.Should().Be(MusicSessionPhase.AudioUnknown);
        sim.Av.Should().Be(AvControlState.PlayingUnknown);
        sim.Audio.Should().Be(AudioPlaneStatus.Unknown);
        sim.MusicEntryTriggered.Should().BeTrue();
        sim.AvSetupFollows.Should().BeTrue();
        sim.PlaylistPathTriggered.Should().BeTrue();
        sim.PlayerStateObserved.Should().BeTrue();
        sim.Music.EtchPlayObserved.Should().BeTrue();
        sim.Music.CoverPresent.Should().BeTrue();
        sim.Music.Playlist.Should().Be("NP-adjacent");
        sim.Music.StatusbarText.Should().Be("Spotify");
    }

    [Fact]
    public void Action_336_and_248_are_separate_behavior_paths()
    {
        var sim = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        sim.AcceptSasLogin();
        sim.Apps.Register(23, MusicRhmiSpine.MusicAppId);
        sim.NoteMusicInitialize();
        sim.ApplySetData(23, MusicRhmiSpine.ModelArtist, "A");
        sim.ApplySetData(23, MusicRhmiSpine.ModelTitle, "T");

        sim.ApplyAction(MusicRhmiSpine.ActionCombined);
        sim.MusicEntryTriggered.Should().BeTrue();
        sim.AvSetupFollows.Should().BeTrue();
        sim.Phase.Should().Be(MusicSessionPhase.MusicEntry);
        sim.PlaylistPathTriggered.Should().BeFalse();
        sim.Emitted.Should().Contain(e => e.Event == "music_entry" && e.ActionId == 336);

        sim.ApplyAction(MusicRhmiSpine.ActionRa);
        sim.PlaylistPathTriggered.Should().BeTrue();
        sim.MusicEntryTriggered.Should().BeTrue();
        sim.Emitted.Should().Contain(e => e.Event == "playlist_path" && e.ActionId == 248);
        // 248 must not clear or replace the 336 music-entry effect.
        sim.AvSetupFollows.Should().BeTrue();
    }

    [Fact]
    public void Av_sequence_after_336_ends_in_play_requested_with_audio_unknown()
    {
        var sim = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        sim.AcceptSasLogin();
        sim.Apps.Register(23, MusicRhmiSpine.MusicAppId);
        sim.ApplySetData(23, MusicRhmiSpine.ModelArtist, "Halestorm");
        sim.ApplySetData(23, MusicRhmiSpine.ModelTitle, "track");
        sim.ApplyAction(MusicRhmiSpine.ActionCombined);

        sim.OnAvCreate(1);
        sim.Av.Should().Be(AvControlState.Created);
        sim.OnAvRequestConnection();
        sim.Av.Should().Be(AvControlState.Connected);
        sim.Phase.Should().Be(MusicSessionPhase.AvConnected);

        sim.OnAvPlayerStateChanged("PLAY");
        sim.Av.Should().Be(AvControlState.PlayingUnknown);
        sim.Phase.Should().Be(MusicSessionPhase.AudioUnknown);
        sim.Audio.Should().Be(AudioPlaneStatus.Unknown);
        sim.Music.EtchPlayObserved.Should().BeTrue();
    }

    [Fact]
    public void Negative_states_are_valid_not_errors()
    {
        var auth = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        auth.RejectAuth();
        auth.Phase.Should().Be(MusicSessionPhase.AuthRejected);
        auth.SasLoginAccepted.Should().BeFalse();

        var av = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        av.AcceptSasLogin();
        av.ApplyAction(MusicRhmiSpine.ActionCombined);
        av.OnAvCreate(1);
        av.DenyAvConnection();
        av.Phase.Should().Be(MusicSessionPhase.AvConnectionDenied);
        av.Av.Should().Be(AvControlState.ConnectionDenied);

        var audio = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim);
        audio.AcceptSasLogin();
        audio.Apps.Register(23, MusicRhmiSpine.MusicAppId);
        audio.ApplySetData(23, MusicRhmiSpine.ModelArtist, "X");
        audio.ApplySetData(23, MusicRhmiSpine.ModelTitle, "Y");
        audio.ApplyAction(MusicRhmiSpine.ActionCombined);
        audio.OnAvCreate(1);
        audio.OnAvRequestConnection();
        audio.OnAvPlayerStateChanged("PLAY");
        audio.MarkAudioNotObserved();
        audio.Audio.Should().Be(AudioPlaneStatus.NotObserved);
        audio.Phase.Should().Be(MusicSessionPhase.AudioUnknown);
        audio.Music.HasMinimalNowPlayingSpine().Should().BeTrue();
    }

    [Fact]
    public void Wire_av_requestConnection_advances_behavioral_av_state()
    {
        var stub = new EtchSasStub(
            challenge: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
            simulatorMode: SimulatorMode.BehavioralSim);

        stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.AvCreate,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]));
        stub.Behavioral.Av.Should().Be(AvControlState.Created);

        stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.AvRequestConnection,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(2, forceI64: true))]));
        stub.Behavioral.Av.Should().Be(AvControlState.Connected);

        stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.AvPlayerStateChanged,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(3, forceI64: true))]));
        stub.Behavioral.Av.Should().Be(AvControlState.PlayingUnknown);
        stub.Behavioral.Audio.Should().Be(AudioPlaneStatus.Unknown);
        stub.LastEvent.Should().Be("av_playerStateChanged_observed");
    }
}
