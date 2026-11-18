using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;

namespace iDriveSim.Transport.Abstractions;

public sealed record TransportCapabilities(
    TransportKind Kind,
    string Availability,
    string Summary,
    EvidenceMetadata Evidence);

public interface ITransportDoctor
{
    TransportKind Kind { get; }
    Task ProbeAsync(DoctorReport report, CancellationToken cancellationToken = default);
}
