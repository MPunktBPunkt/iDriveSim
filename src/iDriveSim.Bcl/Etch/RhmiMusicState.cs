namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Reconstructed Music Now-Playing state (Handle 23).
/// Spotify is the active media source — not a separate RHMI/AM application.
/// Etch control-plane "playing" is separate from <see cref="AudioPlaneStatus"/>.
/// </summary>
public sealed class RhmiMusicState
{
    public string? Source { get; set; }
    public string? Artist { get; set; }
    public string? Title { get; set; }
    public string? SecondaryTitle { get; set; }
    public string? Album { get; set; }
    public string? Position { get; set; }
    public string? Duration { get; set; }
    public double? Progress { get; set; }
    public int? ProgressGauge { get; set; }

    /// <summary>Cover model 456 / 455 observed (bytes may be opaque — presence is enough).</summary>
    public bool CoverPresent { get; set; }

    /// <summary>Toolbar <c>imageIdModel</c> 465–475 → catalog IMAGEID.</summary>
    public IReadOnlyDictionary<int, int> ToolbarImageIds => _toolbarImageIds;

    private readonly Dictionary<int, int> _toolbarImageIds = [];

    /// <summary>Gallery id of the cover image when the phone sent PNG or JPEG bytes.</summary>
    public string? CoverImageId { get; set; }

    /// <summary>Playlist / table model 458 (opaque string or presence marker).</summary>
    public string? Playlist { get; set; }

    /// <summary>Decoded playlist labels. Empty after a source change or an empty table.</summary>
    public IReadOnlyList<string>? PlaylistRows { get; set; }

    /// <summary>Count of display updates. Opaque non-text values do not increment it.</summary>
    public int Updates { get; private set; }

    public int? LastModelId { get; private set; }

    /// <summary>Statusbar provider text model 655.</summary>
    public string? StatusbarText { get; set; }

    /// <summary>
    /// Etch/UI progress hint only — does <b>not</b> prove audible audio.
    /// Prefer <see cref="EtchPlayObserved"/> + audio plane for E2E claims.
    /// </summary>
    public bool ProgressSuggestsPlaying { get; set; }

    /// <summary>av_playerStateChanged(PLAY) observed on control plane.</summary>
    public bool EtchPlayObserved { get; set; }

    public IReadOnlyDictionary<int, string?> ModelSnapshot() =>
        new Dictionary<int, string?>
        {
            [MusicRhmiSpine.ModelSource] = Source,
            [MusicRhmiSpine.ModelArtist] = Artist,
            [MusicRhmiSpine.ModelAlbumOrTitle] = Album ?? Title,
            [MusicRhmiSpine.ModelTitle] = Title,
            [MusicRhmiSpine.ModelCurrentTime] = Position,
            [MusicRhmiSpine.ModelElapsingTime] = Duration,
            [MusicRhmiSpine.ModelPlaylist] = Playlist,
            [MusicRhmiSpine.ModelStatusbarText] = StatusbarText,
            [MusicRhmiSpine.ModelCover] = CoverPresent ? "present" : null,
        };

    public void ApplySetData(int modelId, string? value)
    {
        switch (modelId)
        {
            case MusicRhmiSpine.ModelSource:
                if (!string.IsNullOrEmpty(Source)
                    && !string.Equals(Source, value, StringComparison.Ordinal))
                {
                    Artist = null;
                    Title = null;
                    SecondaryTitle = null;
                    Album = null;
                    Position = null;
                    Duration = null;
                    Progress = null;
                    ProgressGauge = null;
                    CoverPresent = false;
                    CoverImageId = null;
                    StatusbarText = null;
                    Playlist = null;
                    PlaylistRows = Array.Empty<string>();
                }

                Source = value;
                break;
            case MusicRhmiSpine.ModelArtist:
                Artist = KeepUnscrolled(Artist, value);
                break;
            case MusicRhmiSpine.ModelAlbumOrTitle:
                Album = KeepUnscrolled(Album, value);
                if (string.IsNullOrEmpty(Title))
                {
                    Title = value;
                }

                if (string.IsNullOrEmpty(SecondaryTitle))
                {
                    SecondaryTitle = value;
                }

                break;
            case MusicRhmiSpine.ModelTitle:
                Title = KeepUnscrolled(Title, value);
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
                    ProgressSuggestsPlaying = p is > 0 and < 1 || ProgressSuggestsPlaying;
                }

                break;
            case MusicRhmiSpine.ModelProgressGauge:
                if (int.TryParse(value, out var g))
                {
                    ProgressGauge = g;
                }

                break;
            case MusicRhmiSpine.ModelCover:
            case MusicRhmiSpine.ModelAlbumArtSmall:
                // Presence is enough (JPEG bytes stay opaque in lab).
                CoverPresent = CoverPresent || !string.IsNullOrWhiteSpace(value);
                break;
            case MusicRhmiSpine.ModelPlaylist:
                Playlist = value;
                break;
            case MusicRhmiSpine.ModelStatusbarText:
                StatusbarText = value;
                break;
        }
    }

    /// <summary>
    /// Live AAIdrive often omits model 444 (source) while filling 445–447 continuously
    /// (LAB_HOME_LIVE_DEEP_20261121). Artist+title is enough to project NP.
    /// </summary>
    public bool HasMinimalNowPlayingSpine() =>
        !string.IsNullOrEmpty(Artist) && !string.IsNullOrEmpty(Title);

    /// <summary>
    /// AAIdrive scrolls a line by sending a shorter suffix of the same text.
    /// That marquee must not replace the full title already stored.
    /// </summary>
    private static string? KeepUnscrolled(string? current, string? incoming)
    {
        if (string.IsNullOrEmpty(incoming))
        {
            return incoming;
        }

        if (!string.IsNullOrEmpty(current)
            && current.Length > incoming.Length
            && current.EndsWith(incoming, StringComparison.Ordinal))
        {
            return current;
        }

        return incoming;
    }

    public void NoteUpdate(int modelId)
    {
        Updates++;
        LastModelId = modelId;
    }

    public void SetPlaylist(IReadOnlyList<string> rows)
    {
        PlaylistRows = rows.ToArray();
        Playlist = PlaylistRows.Count == 0 ? "" : string.Join("\n", PlaylistRows);
    }

    public void SetToolbarImageId(int modelId, int imageId) => _toolbarImageIds[modelId] = imageId;

    public void ClearDisplayed()
    {
        Source = null;
        Artist = null;
        Title = null;
        SecondaryTitle = null;
        Album = null;
        Position = null;
        Duration = null;
        Progress = null;
        ProgressGauge = null;
        CoverPresent = false;
        CoverImageId = null;
        _toolbarImageIds.Clear();
        Playlist = null;
        PlaylistRows = null;
        StatusbarText = null;
        ProgressSuggestsPlaying = false;
        EtchPlayObserved = false;
        Updates = 0;
        LastModelId = null;
    }
}
