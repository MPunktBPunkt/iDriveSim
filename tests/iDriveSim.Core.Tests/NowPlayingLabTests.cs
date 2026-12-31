using FluentAssertions;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Tests;

public sealed class NowPlayingLabTests
{
    [Fact]
    public void Rotate_on_now_playing_cycles_display_without_moving_nav_selection()
    {
        Environment.SetEnvironmentVariable("IDRIVESIM_NP_ROTATE_CYCLE", "1");
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var runtime = new HuRuntime(clock, new DiagnosticEventCollector());
        runtime.Apply(ControllerAction.Media);
        var music = new NowPlayingInfo(
            FakeMediaSourceProvider.SpotifyId,
            "Spotify",
            Artist: "Artist",
            TrackTitle: "Track",
            Duration: "3:00",
            Position: "0:10");
        runtime.ApplyMusicNowPlaying(music);
        runtime.State.Media.NowPlayingDisplay.Should().Be(NowPlayingDisplayMode.Cover);

        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(SpotifyNowPlayingScreenProjector.NavNowPlaying);
        runtime.State.Media.NowPlayingDisplay.Should().Be(NowPlayingDisplayMode.Metadata);

        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Media.NowPlayingDisplay.Should().Be(NowPlayingDisplayMode.Progress);
    }

    [Fact]
    public void Tick_advances_simulated_position_when_duration_present()
    {
        Environment.SetEnvironmentVariable("IDRIVESIM_PLAYBACK_SIM", "1");
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new FakeClock(start);
        var runtime = new HuRuntime(clock, new DiagnosticEventCollector());
        runtime.ApplyMusicNowPlaying(new NowPlayingInfo(
            "app.music",
            "Handy-Musik",
            Artist: "A",
            TrackTitle: "T",
            Duration: "3:00",
            Position: "0:00"));

        runtime.Tick();
        clock.Advance(TimeSpan.FromSeconds(30));
        runtime.Tick();

        runtime.State.Media.NowPlaying!.Position.Should().Be("0:30");
        runtime.State.Media.NowPlaying.Progress.Should().BeApproximately(30 / 180.0, 0.01);
    }

    [Fact]
    public void Projected_track_metadata_includes_npDisplay()
    {
        var state = new HuRuntimeState(
            DateTimeOffset.UtcNow,
            new NavigationState(
                ScreenIds.SpotifyNowPlaying,
                SpotifyNowPlayingScreenProjector.NavNowPlaying,
                [ScreenIds.MediaSources],
                "media"),
            new MediaState(
                [],
                null,
                new NowPlayingInfo("app.music", "Handy", TrackTitle: "T", Artist: "A"),
                NowPlayingDisplay: NowPlayingDisplayMode.Progress),
            new CommunicationState([]),
            new HomeState([]));

        var screen = SpotifyNowPlayingScreenProjector.Project(state);
        var track = screen.Items!.Single(i => i.Type == "track");
        track.Metadata!["npDisplay"].Should().Be("progress");
    }
}