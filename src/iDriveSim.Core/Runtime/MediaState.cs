using iDriveSim.Core.Media;

namespace iDriveSim.Core.Runtime;

/// <summary>
/// Media domain slice. <see cref="ActiveSourceId"/> is independent of navigation selection.
/// </summary>
public sealed record MediaState(
    IReadOnlyList<MediaSource> Sources,
    string? ActiveSourceId);
