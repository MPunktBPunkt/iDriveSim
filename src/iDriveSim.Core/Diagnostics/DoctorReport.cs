namespace iDriveSim.Core.Diagnostics;

public enum DoctorSeverity
{
    Ok,
    Info,
    Warning,
    Error
}

public sealed record DoctorFinding(
    string Code,
    DoctorSeverity Severity,
    string Title,
    string Detail,
    string? Remediation = null);

public sealed class DoctorReport
{
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public string HostName { get; init; } = Environment.MachineName;
    public List<DoctorFinding> Findings { get; } = new();

    public bool IsHealthy => Findings.All(f => f.Severity is DoctorSeverity.Ok or DoctorSeverity.Info);

    public void Add(DoctorFinding finding) => Findings.Add(finding);
}
