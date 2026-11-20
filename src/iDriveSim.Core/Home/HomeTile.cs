using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Home;

/// <summary>Home carousel tile (FIELD photos + Operator tile order).</summary>
public sealed record HomeTile(
    string Id,
    string Title,
    string Icon,
    string Kind,
    string? Line1 = null,
    string? Line2 = null,
    string? HeroText = null,
    string? ArtworkTag = null,
    EvidenceMetadata? Evidence = null);
