namespace iDriveSim.Core.Evidence;

/// <summary>
/// Attached to protocol rules, fixtures, and simulated responses.
/// </summary>
public sealed record EvidenceMetadata(
    EvidenceStatus Status,
    string Source,
    double Confidence,
    DateTimeOffset? ObservedAt = null,
    string? Notes = null,
    ImplementationStatus Implementation = ImplementationStatus.Implemented)
{
    public static EvidenceMetadata Unknown(string reason, ImplementationStatus impl = ImplementationStatus.Stub) =>
        new(EvidenceStatus.Unknown, "unknown", 0.0, Notes: reason, Implementation: impl);

    public static EvidenceMetadata Measured(string source, double confidence, string? notes = null) =>
        new(EvidenceStatus.Measured, source, confidence, ObservedAt: null, Notes: notes);

    public static EvidenceMetadata Field(string source, double confidence = 1.0, string? notes = null) =>
        new(EvidenceStatus.Field, source, confidence, Notes: notes);

    public static EvidenceMetadata Fact(string source, string? notes = null) =>
        new(EvidenceStatus.Fact, source, 1.0, Notes: notes);

    public static EvidenceMetadata Hypothesis(string source, double confidence, string? notes = null) =>
        new(EvidenceStatus.Hypothesis, source, confidence, Notes: notes);

    public static EvidenceMetadata Inference(string source, double confidence, string? notes = null) =>
        new(EvidenceStatus.Inference, source, confidence, Notes: notes);
}
