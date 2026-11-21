using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// FIELD catalog for Mobile Geräte.
/// Photo: <c>Pictures/mobile-geraete-neues-geraet-verbinden.jpg</c>.
/// </summary>
public static class FakeManageDevicesProvider
{
    public const string NewDeviceId = "device.new";
    public const string KnownSectionId = "device.section.known";
    public const string OnePlus12Id = FakeMediaSourceProvider.OnePlus12Id;
    public const string BtAnalyzerPhoneId = FakeMediaSourceProvider.BtAnalyzerPhoneId;
    public const string PiDriveId = FakeMediaSourceProvider.PiDriveId;
    public const string IphoneId = "device.iphone";

    private static readonly EvidenceMetadata PhotoEvidence = EvidenceMetadata.Field(
        "Pictures/mobile-geraete-neues-geraet-verbinden.jpg",
        notes: "Neues Gerät / verbundenes Gerät / Bekannte Geräte");

    /// <summary>
    /// Builds list: Neues Gerät verbinden → connected peer (if any) → Bekannte Geräte → other peers.
    /// No fake connected peer: only <paramref name="connectedPeerId"/> (active BT audio) is connected.
    /// </summary>
    public static IReadOnlyList<MobileDevice> CreateDevices(string? connectedPeerId = null)
    {
        var connectedId = string.IsNullOrWhiteSpace(connectedPeerId) ? null : connectedPeerId;

        var catalog = new (string Id, string Label, bool Phone, bool Music, bool Screen)[]
        {
            (OnePlus12Id, "OnePlus 12", true, true, true),
            (BtAnalyzerPhoneId, "BT-Analyzer-Phone", false, false, false),
            (PiDriveId, "PiDrive", false, false, false),
            (IphoneId, "iPhone", false, false, false)
        };

        var items = new List<MobileDevice>
        {
            new(
                NewDeviceId,
                "Neues Gerät verbinden",
                "action",
                Evidence: PhotoEvidence)
        };

        if (connectedId is not null)
        {
            foreach (var d in catalog.Where(c =>
                         string.Equals(c.Id, connectedId, StringComparison.Ordinal)))
            {
                items.Add(new MobileDevice(
                    d.Id,
                    d.Label,
                    "connected",
                    CapPhone: d.Phone,
                    CapMusic: d.Music,
                    CapScreen: d.Screen,
                    Evidence: PhotoEvidence));
            }
        }

        items.Add(new MobileDevice(
            KnownSectionId,
            "Bekannte Geräte",
            "section",
            Selectable: false,
            Evidence: PhotoEvidence));

        foreach (var d in catalog.Where(c =>
                     connectedId is null
                     || !string.Equals(c.Id, connectedId, StringComparison.Ordinal)))
        {
            items.Add(new MobileDevice(
                d.Id,
                d.Label,
                "known",
                CapPhone: d.Phone,
                CapMusic: d.Music,
                CapScreen: d.Screen,
                Evidence: PhotoEvidence));
        }

        return items;
    }
}
