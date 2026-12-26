namespace iDriveSim.Core.Media;

/// <summary>One projected phone menu session. Not a Bluetooth link.</summary>
public sealed record PhoneMediaSession(
    string SessionId,
    string Origin,
    string Sas,
    string? Verify,
    int Capabilities,
    IReadOnlyList<MediaSource> Apps,
    int AmRegistrations,
    int SetDataCount,
    int? MusicHandle,
    int MusicUpdates,
    int? LastModelId,
    NowPlayingInfo? Music,
    IReadOnlyList<RhmiMenu>? Menus = null,
    int? LiveMirrorModelId = null,
    int LiveMirrorBytes = 0);
