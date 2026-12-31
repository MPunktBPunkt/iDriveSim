using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// Metadata / now-playing panel (FM photo layout; BT peer uses device name as header).
/// Evidence: <c>Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg</c> + Operator 2026-11-20.
/// </summary>
public sealed record NowPlayingInfo(
    string SourceId,
    string HeaderTitle,
    string? StatusLine = null,
    string? Artist = null,
    string? TrackTitle = null,
    string? ArtworkTag = null,
    EvidenceMetadata? Evidence = null,
    string? Album = null,
    string? Position = null,
    string? Duration = null,
    double? Progress = null,
    int? ProgressGauge = null,
    IReadOnlyList<string>? MenuRows = null,
    string? ProviderText = null,
    string? ArtworkUrl = null)
{
    /// <summary>Cover and playback fields for the now-playing panel. Empty when nothing arrived.</summary>
    public IReadOnlyDictionary<string, string>? ArtworkMetadata(NowPlayingDisplayMode display = NowPlayingDisplayMode.Cover)
    {
        var map = new Dictionary<string, string>
        {
            ["npDisplay"] = display switch
            {
                NowPlayingDisplayMode.Metadata => "metadata",
                NowPlayingDisplayMode.Progress => "progress",
                _ => "cover",
            },
        };
        if (!string.IsNullOrEmpty(ArtworkUrl))
        {
            map["artwork"] = ArtworkUrl;
        }

        if (!string.IsNullOrEmpty(Position))
        {
            map["position"] = Position;
        }

        if (!string.IsNullOrEmpty(Duration))
        {
            map["duration"] = Duration;
        }

        if (Progress is double progress)
        {
            map["progress"] = progress.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (ProgressGauge is int gauge and >= 0 and <= 100)
        {
            map["progress"] = (gauge / 100d).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        return map.Count == 0 ? null : map;
    }
}
