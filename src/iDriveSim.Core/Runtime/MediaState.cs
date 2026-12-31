using iDriveSim.Core.Media;

namespace iDriveSim.Core.Runtime;

/// <summary>
/// Media domain slice. <see cref="ActiveSourceId"/> is independent of navigation selection.
/// </summary>
public sealed record MediaState(
    IReadOnlyList<MediaSource> Sources,
    string? ActiveSourceId,
    NowPlayingInfo? NowPlaying = null,
    IReadOnlyList<RadioStation>? FmStations = null,
    string? ActiveStationId = null,
    /// <summary>
    /// FIELD: when true, Media/Radio shows AAIdrive apps
    /// (Screen Mirroring, Bluetooth, Spotify, YouTube) —
    /// <c>Pictures/media-radio-screen-mirroring-auswahl.jpg</c>.
    /// </summary>
    bool AaidriveConnected = false,
    /// <summary>Mobile Geräte list (Neues Gerät / connected / Bekannte Geräte).</summary>
    IReadOnlyList<MobileDevice>? Devices = null,
    /// <summary>BT peer id while HU auto-pairs (connecting dialog).</summary>
    string? PairingPeerId = null,
    string? PairingPeerLabel = null,
    DateTimeOffset? PairingStartedAt = null,
    PhoneMediaSession? PhoneSession = null,
    NowPlayingDisplayMode NowPlayingDisplay = NowPlayingDisplayMode.Cover,
    DateTimeOffset? PlaybackSimStartedAt = null,
    int PlaybackSimStartSeconds = 0);
