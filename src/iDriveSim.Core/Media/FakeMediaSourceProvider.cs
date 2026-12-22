using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// Deterministic FIELD-backed Media/Radio catalogs for lab runtime / tests.
/// Default = current idrivesim lab peers (Operator 2026-11-20).
/// </summary>
public static class FakeMediaSourceProvider
{
    public const string SavedStationsId = "source.saved-stations";
    public const string FmId = "source.fm";
    public const string AmId = "source.am";
    public const string CdId = "source.cd";
    public const string HuProbeId = "source.hu-probe";
    public const string PiDriveId = "source.pidrive";
    public const string BtAnalyzerPhoneId = "source.bt-analyzer-phone";
    public const string OnePlus12Id = "source.oneplus-12";
    public const string ScreenMirroringId = "source.screen-mirroring";
    public const string BluetoothId = "source.bluetooth";
    public const string SpotifyId = "source.spotify";
    public const string YoutubeId = "source.youtube";
    public const string SoundId = "menu.sound";
    public const string ManageDevicesId = "menu.manage-devices";
    public const string CustomizeMenuId = "menu.customize";
    public const string AppsMenuId = "menu.apps";
    public const string AudibleId = "source.audible";

    private static readonly EvidenceMetadata PhotoQuellenEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-quellen-fm-pidrive.jpg",
        notes: "Photo baseline Quellenliste; hu-probe = USB");

    private static readonly EvidenceMetadata LabListEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-geraete-und-menu.jpg",
        notes: "Lab Media/Radio: FM/AM/CD + BT peers + Klang / Geräte / Menü anpassen (Operator 2026-11-20)");

    private static readonly EvidenceMetadata AaidriveEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-screen-mirroring-auswahl.jpg",
        notes: "AAIdrive-connected entries: Screen Mirroring, Bluetooth, Spotify, YouTube");

    private static readonly EvidenceMetadata DevicesEvidence = EvidenceMetadata.Field(
        "Pictures/media-radio-quellen-gespeicherte-sender.jpg",
        notes: "BT audio peers in Quellenliste");

    /// <summary>
    /// Current idrivesim lab Media/Radio list (Operator):
    /// FM, AM, CD, BT-Analyzer-Phone, OnePlus 7T (lab phone), then Klang / Mobile Geräte verwalten / Menü anpassen / Apps.
    /// </summary>
    public static IReadOnlyList<MediaSource> CreateDefaultSources() =>
    [
        new(FmId, "FM", "radio", "source", Evidence: LabListEvidence),
        new(AmId, "AM", "radio", "source", Evidence: LabListEvidence),
        new(CdId, "CD", "disc", "source", Evidence: LabListEvidence),
        new(BtAnalyzerPhoneId, "BT-Analyzer-Phone", "bluetooth-music", "source", Evidence: LabListEvidence),
        new(OnePlus12Id, "OnePlus 7T", "bluetooth-music", "source", Evidence: LabListEvidence),
        new(SoundId, "Klang", "sound", "menu", Evidence: LabListEvidence),
        new(ManageDevicesId, "Mobile Geräte verwalten", "devices", "menu", Evidence: LabListEvidence),
        new(CustomizeMenuId, "Menü anpassen", "customize", "menu", Evidence: LabListEvidence),
        new(AppsMenuId, "Apps", "apps", "menu", Evidence: EvidenceMetadata.Field(
            "Pictures/media-apps-liste.jpg",
            notes: "Apps-Zeile öffnet Audible, Bluetooth, Spotify, YouTube"))
    ];

    /// <summary>Photo-faithful Quellenliste (USB hu-probe + PiDrive), no footer menus.</summary>
    public static IReadOnlyList<MediaSource> CreatePhotoBaselineSources() =>
    [
        new(SavedStationsId, "Gespeicherte Sender", "star", "source", Evidence: PhotoQuellenEvidence),
        new(FmId, "FM", "radio", "source", Evidence: PhotoQuellenEvidence),
        new(AmId, "AM", "radio", "source", Evidence: PhotoQuellenEvidence),
        new(CdId, "CD", "disc", "source", Evidence: PhotoQuellenEvidence),
        new(HuProbeId, "hu-probe", "usb", "source", Evidence: PhotoQuellenEvidence),
        new(PiDriveId, "PiDrive", "bluetooth-music", "source", Evidence: PhotoQuellenEvidence)
    ];

    /// <summary>
    /// Media/Radio on real HU when AAIdrive is connected.
    /// FIELD scroll frame <c>media-radio-screen-mirroring-auswahl.jpg</c>:
    /// CD → OnePlus 12 → Screen Mirroring → Bluetooth → Spotify → YouTube
    /// (FM/AM above; lab footer menus below).
    /// </summary>
    public static IReadOnlyList<MediaSource> CreateAaidriveConnectedSources() =>
    [
        new(FmId, "FM", "radio", "source", Evidence: LabListEvidence),
        new(AmId, "AM", "radio", "source", Evidence: LabListEvidence),
        new(CdId, "CD", "disc", "source", Evidence: AaidriveEvidence),
        new(OnePlus12Id, "OnePlus 12", "bluetooth-music", "source", Evidence: AaidriveEvidence),
        new(ScreenMirroringId, "Screen Mirroring", "screen-mirroring", "source", Evidence: AaidriveEvidence),
        new(BluetoothId, "Bluetooth", "bluetooth", "source", Evidence: AaidriveEvidence),
        new(SpotifyId, "Spotify", "spotify", "source", Evidence: AaidriveEvidence),
        new(YoutubeId, "YouTube", "youtube", "source", Evidence: AaidriveEvidence),
        ..CreateLabMenuFooter()
    ];

    public static IReadOnlyList<MediaSource> CreateLabMenuFooter() =>
    [
        new(SoundId, "Klang", "sound", "menu", Evidence: LabListEvidence),
        new(ManageDevicesId, "Mobile Geräte verwalten", "devices", "menu", Evidence: LabListEvidence),
        new(CustomizeMenuId, "Menü anpassen", "customize", "menu", Evidence: LabListEvidence),
        new(AppsMenuId, "Apps", "apps", "menu", Evidence: EvidenceMetadata.Field(
            "Pictures/media-apps-liste.jpg",
            notes: "Apps-Zeile öffnet Audible, Bluetooth, Spotify, YouTube"))
    ];

    /// <summary>
    /// Lab FM/AM/CD + phone AM apps + footer. Phone apps replace the static
    /// Screen Mirroring/Spotify overlay when wire <c>am_registerApp</c> is available.
    /// </summary>
    public static IReadOnlyList<MediaSource> MergeLabWithPhoneApps(IReadOnlyList<MediaSource> phoneApps)
    {
        ArgumentNullException.ThrowIfNull(phoneApps);
        var wireEvidence = EvidenceMetadata.Measured(
            "am_registerApp / B3 Field",
            0.9,
            "Phone-registered Connected Apps");
        var normalized = phoneApps
            .Select(a => a with { Evidence = a.Evidence ?? wireEvidence })
            .GroupBy(a => a.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();

        return
        [
            new(FmId, "FM", "radio", "source", Evidence: LabListEvidence),
            new(AmId, "AM", "radio", "source", Evidence: LabListEvidence),
            new(CdId, "CD", "disc", "source", Evidence: LabListEvidence),
            ..normalized,
            ..CreateLabMenuFooter()
        ];
    }

    public static MediaSource FromConnectedApp(string name, string? package, string? category, string? iconUrl = null)
    {
        var id = "app." + (package ?? name).ToLowerInvariant()
            .Replace('.', '-')
            .Replace(' ', '-');
        var icon = name.ToLowerInvariant() switch
        {
            "spotify" => "spotify",
            "youtube" => "youtube",
            "screen mirroring" => "screen-mirroring",
            "bluetooth" => "bluetooth",
            "google" => "google",
            "amazon alexa" => "alexa",
            "pidrive" => "bluetooth-music",
            _ => category is "Multimedia" ? "multimedia" : "app"
        };
        // Stable id for wire-registered PiDrive (package me.pidrive.app → app.me-pidrive-app).
        if (string.Equals(name, "PiDrive", StringComparison.OrdinalIgnoreCase)
            || string.Equals(package, "me.pidrive.app", StringComparison.Ordinal))
        {
            id = PiDriveId;
            icon = "bluetooth-music";
        }

        if (!string.IsNullOrEmpty(iconUrl))
        {
            icon = iconUrl;
        }

        return new MediaSource(id, name, icon, "source", Evidence: AaidriveEvidence);
    }
}
