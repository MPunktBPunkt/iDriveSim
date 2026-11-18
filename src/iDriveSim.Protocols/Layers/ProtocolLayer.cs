namespace iDriveSim.Protocols.Layers;

/// <summary>Post-BCL layer placeholders. MVP does not implement these fully.</summary>
public enum ProtocolLayerKind
{
    Bcl,
    Etch,
    Sas,
    Rhmi,
    Mux,
    Aoa,
    UsbMsc
}

public interface IProtocolLayer
{
    ProtocolLayerKind Kind { get; }
    bool IsEnabled { get; }
    string StatusSummary { get; }
}

public sealed class StubProtocolLayer : IProtocolLayer
{
    public StubProtocolLayer(ProtocolLayerKind kind, bool enabled, string statusSummary)
    {
        Kind = kind;
        IsEnabled = enabled;
        StatusSummary = statusSummary;
    }

    public ProtocolLayerKind Kind { get; }
    public bool IsEnabled { get; }
    public string StatusSummary { get; }
}
