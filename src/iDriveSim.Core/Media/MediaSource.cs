using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// Domain media source entry. Active vs selected is owned by MediaState / NavigationState, not this record.
/// </summary>
public sealed record MediaSource(
    string Id,
    string Label,
    string Icon,
    string Kind,
    bool Enabled = true,
    bool Selectable = true,
    EvidenceMetadata? Evidence = null);
