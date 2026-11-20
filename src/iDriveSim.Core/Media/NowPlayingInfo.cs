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
    EvidenceMetadata? Evidence = null);
