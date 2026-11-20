using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Communication;

/// <summary>Entry in the Kommunikation root list (FIELD photo).</summary>
public sealed record CommunicationMenuEntry(
    string Id,
    string Label,
    string? Icon = null,
    bool Enabled = true,
    bool Selectable = true,
    EvidenceMetadata? Evidence = null);
