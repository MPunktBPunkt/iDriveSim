using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// Entry on <c>media.devices</c> (Mobile Geräte verwalten).
/// FIELD: <c>Pictures/mobile-geraete-neues-geraet-verbinden.jpg</c>.
/// </summary>
public sealed record MobileDevice(
    string Id,
    string Label,
    /// <summary>action | connected | section | known</summary>
    string Role,
    bool Enabled = true,
    bool Selectable = true,
    bool CapPhone = false,
    bool CapMusic = false,
    bool CapScreen = false,
    EvidenceMetadata? Evidence = null);
