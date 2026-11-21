using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>Lab stub now-playing payloads for activated sources.</summary>
public static class FakeNowPlayingProvider
{
    private static readonly EvidenceMetadata FmEvidence = EvidenceMetadata.Field(
        "Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg",
        notes: "FM metadata view: header FM, status ANTENNE, artist/title");

    private static readonly EvidenceMetadata BtEvidence = EvidenceMetadata.Field(
        "Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg",
        notes: "BT peer activation: header = device name; same metadata layout (Operator 2026-11-20)");

    public static NowPlayingInfo ForSource(MediaSource source) =>
        source.Id switch
        {
            FakeMediaSourceProvider.FmId => FakeFmStationProvider.CreateDefaultNowPlaying(),
            FakeMediaSourceProvider.AmId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "AM",
                StatusLine: "ANTENNE",
                Artist: null,
                TrackTitle: null,
                Evidence: FmEvidence),
            FakeMediaSourceProvider.CdId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "CD",
                Evidence: FmEvidence),
            FakeMediaSourceProvider.SpotifyId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "Spotify",
                StatusLine: "Spotify",
                Artist: "Halestorm, I Prevail",
                TrackTitle: "can u see me in the dark?",
                ArtworkTag: null,
                Evidence: EvidenceMetadata.Field(
                    "Pictures/spotify-now-playing-tenacious-d-rize-of-the-fenix.jpg",
                    notes: "Lab stub NP until Handle-23 setData 445–447 arrives")),
            FakeMediaSourceProvider.YoutubeId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "YouTube",
                StatusLine: "YouTube",
                Artist: "YouTube Music",
                TrackTitle: "Wiedergabe bereit",
                Evidence: EvidenceMetadata.Field(
                    "Pictures/media-radio-screen-mirroring-auswahl.jpg",
                    notes: "YouTube list entry FIELD; innenseite Partial")),
            FakeMediaSourceProvider.BluetoothId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "Bluetooth",
                StatusLine: "Bluetooth",
                Artist: "A2DP",
                TrackTitle: "Warte auf Metadaten…",
                Evidence: BtEvidence),
            FakeMediaSourceProvider.ScreenMirroringId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "Screen Mirroring",
                StatusLine: "Screen Mirroring",
                Artist: null,
                TrackTitle: "Bildschirmübertragung",
                Evidence: EvidenceMetadata.Field(
                    "Pictures/media-radio-screen-mirroring-auswahl.jpg",
                    notes: "Screen Mirroring FIELD list entry")),
            FakeMediaSourceProvider.PiDriveId => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: "PiDrive",
                StatusLine: "PiDrive",
                Artist: "PiDrive Menu",
                TrackTitle: "RHMI Field Probe",
                Evidence: EvidenceMetadata.Measured(
                    "am_registerApp + Music NP spine",
                    0.85,
                    "Lab: PiDrive Connected-App entry")),
            _ when IsBluetoothAudio(source) => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: source.Label,
                StatusLine: null,
                Artist: "A2DP",
                TrackTitle: "Warte auf Metadaten…",
                ArtworkTag: null,
                Evidence: BtEvidence),
            _ => new NowPlayingInfo(
                SourceId: source.Id,
                HeaderTitle: source.Label,
                Evidence: EvidenceMetadata.Unknown("No FIELD metadata for this source yet"))
        };

    public static bool IsBluetoothAudio(MediaSource source) =>
        // PiDriveId is the Connected-App / AM entry (not a BT peer) — exclude from pairing.
        !string.Equals(source.Id, FakeMediaSourceProvider.PiDriveId, StringComparison.Ordinal)
        && (string.Equals(source.Icon, "bluetooth-music", StringComparison.Ordinal)
            || source.Id is FakeMediaSourceProvider.BtAnalyzerPhoneId
                or FakeMediaSourceProvider.OnePlus12Id);
}
