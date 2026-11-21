using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Features;

public enum ExperimentalFeature
{
    Etch,
    Rhmi,
    Aoa,
    UsbMsc,
    Sas,
    Mux
}

public sealed record FeatureDescriptor(
    ExperimentalFeature Feature,
    ImplementationStatus Implementation,
    EvidenceMetadata Evidence,
    bool Enabled);

public sealed class ExperimentalFeatureRegistry
{
    private readonly Dictionary<ExperimentalFeature, FeatureDescriptor> _features;

    public ExperimentalFeatureRegistry()
    {
        _features = new Dictionary<ExperimentalFeature, FeatureDescriptor>
        {
            [ExperimentalFeature.Etch] = new(ExperimentalFeature.Etch, ImplementationStatus.Partial,
                EvidenceMetadata.Measured("bt-analyzer B3 Gate B + lab stub", 0.95, "Etch dispatch + SAS/RHMI/AM; caps body still lab-small"), false),
            [ExperimentalFeature.Rhmi] = new(ExperimentalFeature.Rhmi, ImplementationStatus.Partial,
                EvidenceMetadata.Measured("B3 Handle-23 Music NP spine", 0.9, "Behavioral Sim 444–447/660/661/336/248; full UI OPEN"), false),
            [ExperimentalFeature.Aoa] = new(ExperimentalFeature.Aoa, ImplementationStatus.NotImplemented,
                EvidenceMetadata.Unknown("USB-AOA BCL wire still UNKNOWN for target HU"), false),
            [ExperimentalFeature.UsbMsc] = new(ExperimentalFeature.UsbMsc, ImplementationStatus.NotImplemented,
                EvidenceMetadata.Measured("hu-probe MSC plane", 0.9, "Orthogonal storage plane; out of MVP"), false),
            [ExperimentalFeature.Sas] = new(ExperimentalFeature.Sas, ImplementationStatus.Partial,
                EvidenceMetadata.Measured("Field Gate B CLOSED; Observe/Strict RSA-VERIFY", 0.95, "Lab AcceptAny; standalone signer OPEN"), false),
            [ExperimentalFeature.Mux] = new(ExperimentalFeature.Mux, ImplementationStatus.Partial,
                EvidenceMetadata.Inference("BCL OPEN/DATA/CLOSE pair model", 0.7, "Basic OPEN tracking only"), false),
        };
    }

    public IReadOnlyCollection<FeatureDescriptor> All => _features.Values;

    public FeatureDescriptor Get(ExperimentalFeature feature) => _features[feature];

    public bool IsEnabled(ExperimentalFeature feature) => _features[feature].Enabled;
}
