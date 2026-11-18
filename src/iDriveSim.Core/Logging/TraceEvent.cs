using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Logging;

public enum TraceDirection
{
    In,
    Out,
    Internal
}

public sealed record TraceEvent(
    DateTimeOffset Timestamp,
    string Category,
    TraceDirection Direction,
    string Message,
    string? SessionId = null,
    string? HexPreview = null,
    EvidenceMetadata? Evidence = null);
