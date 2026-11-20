using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

public sealed record RadioStation(
    string Id,
    string Label,
    bool Favorite = false,
    EvidenceMetadata? Evidence = null);
