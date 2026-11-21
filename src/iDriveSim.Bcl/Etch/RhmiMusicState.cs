namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Reconstructed Music Now-Playing state (Handle 23).
/// Spotify is the active media source — not a separate RHMI/AM application.
/// </summary>
public sealed class RhmiMusicState
{
    public string? Source { get; set; }
    public string? Artist { get; set; }
    public string? Title { get; set; }
    public string? Album { get; set; }
    public string? Position { get; set; }
    public string? Duration { get; set; }
    public double? Progress { get; set; }
    public int? ProgressGauge { get; set; }
    public bool Playing { get; set; }

    public IReadOnlyDictionary<int, string?> ModelSnapshot() =>
        new Dictionary<int, string?>
        {
            [MusicRhmiSpine.ModelSource] = Source,
            [MusicRhmiSpine.ModelArtist] = Artist,
            [MusicRhmiSpine.ModelAlbumOrTitle] = Album ?? Title,
            [MusicRhmiSpine.ModelTitle] = Title,
            [MusicRhmiSpine.ModelCurrentTime] = Position,
            [MusicRhmiSpine.ModelElapsingTime] = Duration,
        };

    public void ApplySetData(int modelId, string? value)
    {
        switch (modelId)
        {
            case MusicRhmiSpine.ModelSource:
                Source = value;
                break;
            case MusicRhmiSpine.ModelArtist:
                Artist = value;
                break;
            case MusicRhmiSpine.ModelAlbumOrTitle:
                // Field uses 446 as album/title text; keep Title if 447 already set.
                if (string.IsNullOrEmpty(Album))
                {
                    Album = value;
                }

                if (string.IsNullOrEmpty(Title))
                {
                    Title = value;
                }

                break;
            case MusicRhmiSpine.ModelTitle:
                Title = value;
                break;
            case MusicRhmiSpine.ModelCurrentTime:
                Position = value?.Trim();
                break;
            case MusicRhmiSpine.ModelElapsingTime:
                Duration = value?.Trim();
                break;
            case MusicRhmiSpine.ModelPlaybackProgress:
                if (double.TryParse(
                        value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var p))
                {
                    Progress = p;
                    Playing = p is > 0 and < 1 || Playing;
                }

                break;
            case MusicRhmiSpine.ModelProgressGauge:
                if (int.TryParse(value, out var g))
                {
                    ProgressGauge = g;
                }

                break;
        }
    }

    /// <summary>
    /// Live AAIdrive often omits model 444 (source) while filling 445–447 continuously
    /// (LAB_HOME_LIVE_DEEP_20261121). Artist+title is enough to project NP.
    /// </summary>
    public bool HasMinimalNowPlayingSpine() =>
        !string.IsNullOrEmpty(Artist) && !string.IsNullOrEmpty(Title);
}
