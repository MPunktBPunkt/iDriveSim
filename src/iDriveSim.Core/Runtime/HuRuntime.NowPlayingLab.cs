using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Runtime;

public sealed partial class HuRuntime
{
    private DateTimeOffset? _lastNowPlayingAutoCycleUtc;

    private static readonly string[] NowPlayingDisplayScreenIds =
    [
        ScreenIds.SpotifyNowPlaying,
        ScreenIds.SpotifyRoot,
        ScreenIds.MediaNowPlaying,
        ScreenIds.PhoneMusic,
    ];

    private bool TryCycleNowPlayingDisplayOnRotate(ControllerAction action)
    {
        if (!NowPlayingLabOptions.DisplayCycleOnRotate)
        {
            return false;
        }

        if (!NowPlayingDisplayScreenIds.Contains(_state.Navigation.CurrentScreenId))
        {
            return false;
        }

        var id = _state.Navigation.SelectedItemId;
        if (!IsNowPlayingStageSelection(id))
        {
            return false;
        }

        CycleNowPlayingDisplay(action);
        return true;
    }

    private static bool IsNowPlayingStageSelection(string? selectedItemId) =>
        selectedItemId is SpotifyNowPlayingScreenProjector.NavNowPlaying
            or "spotify.track"
            or PhoneMusicScreenProjector.TrackId;

    private void CycleNowPlayingDisplay(ControllerAction action)
    {
        var next = _state.Media.NowPlayingDisplay switch
        {
            NowPlayingDisplayMode.Cover => NowPlayingDisplayMode.Metadata,
            NowPlayingDisplayMode.Metadata => NowPlayingDisplayMode.Progress,
            _ => NowPlayingDisplayMode.Cover,
        };

        _state = _state with
        {
            Media = _state.Media with { NowPlayingDisplay = next },
            LastUpdate = _clock.UtcNow,
        };
        _lastNowPlayingAutoCycleUtc = _clock.UtcNow;
        Publish(
            "now-playing-display",
            "runtime",
            DiagnosticSeverity.Info,
            trigger: action.ToString(),
            reason: $"Display mode → {next}",
            implementation: ImplementationStatus.Implemented);
    }

    private void AdvanceNowPlayingLab()
    {
        if (NowPlayingLabOptions.AutoCycleDisplay
            && NowPlayingDisplayScreenIds.Contains(_state.Navigation.CurrentScreenId)
            && IsNowPlayingStageSelection(_state.Navigation.SelectedItemId))
        {
            var due = _lastNowPlayingAutoCycleUtc ?? _clock.UtcNow;
            if (_clock.UtcNow - due >= NowPlayingLabOptions.AutoCycleInterval)
            {
                CycleNowPlayingDisplay(ControllerAction.RotateClockwise);
            }
        }

        if (!NowPlayingLabOptions.PlaybackSimulation)
        {
            return;
        }

        var np = _state.Media.NowPlaying ?? _state.Media.PhoneSession?.Music;
        if (np is null)
        {
            return;
        }

        var durationSec = PlaybackClock.ParseClockToSeconds(np.Duration);
        if (durationSec is null or <= 0)
        {
            return;
        }

        var media = _state.Media;
        if (media.PlaybackSimStartedAt is null)
        {
            media = media with
            {
                PlaybackSimStartedAt = _clock.UtcNow,
                PlaybackSimStartSeconds = PlaybackClock.ParseClockToSeconds(np.Position) ?? 0,
            };
        }

        var elapsed = media.PlaybackSimStartSeconds
            + (int)(_clock.UtcNow - media.PlaybackSimStartedAt!.Value).TotalSeconds;
        if (elapsed > durationSec.Value)
        {
            elapsed = durationSec.Value;
        }

        var fraction = elapsed / (double)durationSec.Value;
        var gauge = (int)Math.Round(fraction * 100);
        var updated = np with
        {
            Position = PlaybackClock.FormatSeconds(elapsed),
            Progress = fraction,
            ProgressGauge = gauge,
        };

        _state = _state with
        {
            Media = media with
            {
                NowPlaying = _state.Media.NowPlaying is not null ? updated : _state.Media.NowPlaying,
                PhoneSession = _state.Media.PhoneSession?.Music is not null
                    ? _state.Media.PhoneSession with { Music = updated }
                    : _state.Media.PhoneSession,
            },
            LastUpdate = _clock.UtcNow,
        };
    }

    internal static NowPlayingDisplayMode DisplayFor(HuRuntimeState state) =>
        state.Media.NowPlayingDisplay;
}