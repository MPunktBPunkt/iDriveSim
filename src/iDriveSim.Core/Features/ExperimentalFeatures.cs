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
            [ExperimentalFeature.Etch] = new(ExperimentalFeature.Etch, ImplementationStatus.Stub,
                EvidenceMetadata.Measured("bt-analyzer/technology-audit Etch docs", 0.9, "Post-BCL BMWRemoting; not fully implemented in MVP"), false),
            [ExperimentalFeature.Rhmi] = new(ExperimentalFeature.Rhmi, ImplementationStatus.NotImplemented,
                EvidenceMetadata.Measured("technology-audit bmw-rhmi", 0.85, "Requires SAS/resource auth"), false),
            [ExperimentalFeature.Aoa] = new(ExperimentalFeature.Aoa, ImplementationStatus.NotImplemented,
                EvidenceMetadata.Unknown("USB-AOA BCL wire still UNKNOWN for target HU"), false),
            [ExperimentalFeature.UsbMsc] = new(ExperimentalFeature.UsbMsc, ImplementationStatus.NotImplemented,
                EvidenceMetadata.Measured("hu-probe MSC plane", 0.9, "Orthogonal storage plane; out of MVP"), false),
            [ExperimentalFeature.Sas] = new(ExperimentalFeature.Sas, ImplementationStatus.Stub,
                EvidenceMetadata.Measured("field SAS challenge/login sizes", 0.8, "No crypto; stub only"), false),
            [ExperimentalFeature.Mux] = new(ExperimentalFeature.Mux, ImplementationStatus.Partial,
                EvidenceMetadata.Inference("BCL OPEN/DATA/CLOSE pair model", 0.7, "Basic OPEN tracking only"), false),
        };
    }

    public IReadOnlyCollection<FeatureDescriptor> All => _features.Values;

    public FeatureDescriptor Get(ExperimentalFeature feature) => _features[feature];

    public bool IsEnabled(ExperimentalFeature feature) => _features[feature].Enabled;
}
