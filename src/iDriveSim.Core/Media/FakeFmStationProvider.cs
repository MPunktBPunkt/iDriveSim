using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Media;

/// <summary>
/// FM sender list from <c>Pictures/fm-senderliste-antenne-breakfast-at-tiffanys.jpg</c>.
/// Press FM → Artist / Song header rows + receivable stations.
/// </summary>
public static class FakeFmStationProvider
{
    public const string AntenneId = "fm.antenne";
    public const string AntenneVId = "fm.antennev";
    public const string Bayern2Id = "fm.bayern-2";
    public const string Bayern1Id = "fm.bayern-1";

    private static readonly EvidenceMetadata PhotoEvidence = EvidenceMetadata.Field(
        "Pictures/fm-senderliste-antenne-breakfast-at-tiffanys.jpg",
        notes: "FM list: artist, song, then stations ANTENNE…");

    public static IReadOnlyList<RadioStation> CreateDefaultStations() =>
    [
        new(AntenneId, "ANTENNE", Favorite: true, Evidence: PhotoEvidence),
        new(AntenneVId, "ANTENNEV", Evidence: PhotoEvidence),
        new(Bayern2Id, "Bayern 2", Evidence: PhotoEvidence),
        new(Bayern1Id, "BAYERN 1", Evidence: PhotoEvidence)
    ];

    public static NowPlayingInfo CreateDefaultNowPlaying() =>
        new(
            SourceId: FakeMediaSourceProvider.FmId,
            HeaderTitle: "FM",
            StatusLine: "ANTENNE",
            Artist: "Deep Blue Something",
            TrackTitle: "Breakfast At Tiffany's",
            ArtworkTag: null,
            Evidence: PhotoEvidence);
}
