namespace iDriveSim.Core.State;

public sealed record HuStateTransition(
    DateTimeOffset Timestamp,
    HuState From,
    HuState To,
    string Trigger,
    string? SessionId,
    string Source,
    string? EvidenceContext,
    string? Error);
