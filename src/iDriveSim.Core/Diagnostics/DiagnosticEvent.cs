using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Diagnostics;

public sealed record DiagnosticEvent(
    string Id,
    DateTimeOffset Timestamp,
    string EventType,
    string Source,
    DiagnosticSeverity Severity,
    string? SessionId = null,
    string? StateBefore = null,
    string? StateAfter = null,
    string? Trigger = null,
    string? Reason = null,
    string? PayloadSummary = null,
    EvidenceMetadata? Evidence = null,
    ImplementationStatus? ImplementationStatus = null);
