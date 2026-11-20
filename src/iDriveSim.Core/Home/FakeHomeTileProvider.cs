using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Home;

/// <summary>
/// Home tiles L→R from Operator + Pictures:
/// media-radio-kommunikation, connecteddrive-mein-fahrzeug, mitteilungen-keine.
/// MENU → focus leftmost (Media/Radio).
/// </summary>
public static class FakeHomeTileProvider
{
    public const string MediaRadioId = "home.media-radio";
    public const string CommunicationId = "home.communication";
    public const string ConnectedDriveId = "home.connecteddrive";
    public const string VehicleId = "home.vehicle";
    public const string MessagesId = "home.messages";

    private static readonly EvidenceMetadata MediaComEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-kommunikation.jpg",
        notes: "Home tiles Media/Radio + Kommunikation; MENU focus left");

    private static readonly EvidenceMetadata DriveVehicleEvidence = EvidenceMetadata.Field(
        "Pictures/connecteddrive-mein-fahrzeug.jpg",
        notes: "Home tiles ConnectedDrive + Mein Fahrzeug");

    private static readonly EvidenceMetadata MessagesEvidence = EvidenceMetadata.Field(
        "Pictures/mitteilungen-keine.jpg",
        notes: "Home tile Mitteilungen empty state");

    public static IReadOnlyList<HomeTile> CreateDefaultTiles() =>
    [
        new(
            MediaRadioId,
            "Media/Radio",
            "note",
            "media",
            Line1: "Bruce Springsteen",
            Line2: "Streets Of Philad…",
            ArtworkTag: "POP",
            Evidence: MediaComEvidence),
        new(
            CommunicationId,
            "Kommunikation",
            "phone",
            "communication",
            HeroText: "19",
            Line1: "November 2026",
            Evidence: MediaComEvidence),
        new(
            ConnectedDriveId,
            "ConnectedDrive",
            "globe",
            "connecteddrive",
            Evidence: DriveVehicleEvidence),
        new(
            VehicleId,
            "Mein Fahrzeug",
            "car",
            "vehicle",
            Line1: "5.8 l/100 km",
            Line2: "59.6 km/h",
            Evidence: DriveVehicleEvidence),
        new(
            MessagesId,
            "Mitteilungen",
            "messages-stack",
            "messages",
            HeroText: "0",
            Line1: "Keine Mitteilungen.",
            Evidence: MessagesEvidence)
    ];
}
