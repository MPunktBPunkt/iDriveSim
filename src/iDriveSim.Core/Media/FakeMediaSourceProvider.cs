using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// Deterministic FIELD-backed media source catalog for Phase-2 tests and fake runtime.
/// Labels from Pictures/media-radio-quellen-fm-pidrive.jpg.
/// </summary>
public static class FakeMediaSourceProvider
{
    public const string SavedStationsId = "source.saved-stations";
    public const string FmId = "source.fm";
    public const string AmId = "source.am";
    public const string CdId = "source.cd";
    public const string HuProbeId = "source.hu-probe";
    public const string PiDriveId = "source.pidrive";

    private static readonly EvidenceMetadata PhotoEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-quellen-fm-pidrive.jpg",
        notes: "Media/Radio source list labels observed on HU");

    public static IReadOnlyList<MediaSource> CreateDefaultSources() =>
    [
        new(SavedStationsId, "Gespeicherte Sender", "star", "source", Evidence: PhotoEvidence),
        new(FmId, "FM", "radio", "source", Evidence: PhotoEvidence),
        new(AmId, "AM", "radio", "source", Evidence: PhotoEvidence),
        new(CdId, "CD", "disc", "source", Evidence: PhotoEvidence),
        new(HuProbeId, "hu-probe", "usb", "source", Evidence: PhotoEvidence),
        new(PiDriveId, "PiDrive", "bluetooth-music", "source", Evidence: PhotoEvidence)
    ];
}
