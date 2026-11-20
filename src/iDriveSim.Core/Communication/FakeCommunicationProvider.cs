using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Communication;

/// <summary>
/// FIELD catalog from <c>Pictures/kommunikation-kontakte-menue.jpg</c>.
/// COM → this list (Operator 2026-11-20).
/// </summary>
public static class FakeCommunicationProvider
{
    public const string ContactsId = "com.contacts";
    public const string RecentCallsId = "com.recent-calls";
    public const string DialId = "com.dial";
    public const string ManageDevicesId = "com.manage-devices";
    public const string BmwAssistanceId = "com.bmw-assistance";
    public const string BmwMessagesId = "com.bmw-messages";

    private static readonly EvidenceMetadata PhotoEvidence = EvidenceMetadata.Field(
        "Pictures/kommunikation-kontakte-menue.jpg",
        notes: "Kommunikation root list; COM opens this screen");

    public static IReadOnlyList<CommunicationMenuEntry> CreateDefaultItems() =>
    [
        new(ContactsId, "Kontakte", "contacts", Evidence: PhotoEvidence),
        new(RecentCallsId, "Letzte Anrufe", "recent-calls", Evidence: PhotoEvidence),
        new(DialId, "Nummer wählen", "dial", Evidence: PhotoEvidence),
        new(ManageDevicesId, "Mobile Geräte verwalten", "devices", Evidence: PhotoEvidence),
        new(BmwAssistanceId, "BMW Assistance", "assistance", Evidence: PhotoEvidence),
        new(BmwMessagesId, "BMW Nachrichten", "messages", Evidence: PhotoEvidence)
    ];
}
