namespace iDriveSim.Core.Evidence;

/// <summary>
/// Controlled evidence vocabulary shared with technology-audit / bt-analyzer practice.
/// </summary>
public enum EvidenceStatus
{
    Fact,
    Measured,
    /// <summary>Observed in field (e.g. HU reference photos), not lab-measured wire.</summary>
    Field,
    Inference,
    Hypothesis,
    Unknown
}
