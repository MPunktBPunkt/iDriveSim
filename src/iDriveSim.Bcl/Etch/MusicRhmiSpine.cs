namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Frozen Handle-23 Music Now-Playing spine from B3 Field ∩ DESCRIPTION.
/// Source: FIELD_B3_GATEB_20261121T112446Z / HANDLE23_CORRELATION.
/// </summary>
public static class MusicRhmiSpine
{
    public const int MusicHandle = 23;
    public const string MusicAppId = "me.hufman.androidautoidrive.music";

    public const int ModelSource = 444;
    public const int ModelArtist = 445;
    public const int ModelAlbumOrTitle = 446;
    public const int ModelTitle = 447;
    public const int ModelCurrentTime = 451;
    public const int ModelElapsingTime = 452;
    public const int ModelProgressGauge = 440;
    public const int ModelPlaybackProgress = 462;
    public const int ModelPlaylist = 458;

    public const int EventMultimediaInfo = 660;
    public const int EventStatusbar = 661;

    public const int ActionCombined = 336;
    public const int ActionRa = 248;

    /// <summary>MD5 fingerprint used by Field <c>checkResource</c> (wire).</summary>
    public const string DescriptionMd5Hex = "e9e31c31110680e13b7a112a7d77eb55";

    /// <summary>SHA-256 of the same DESCRIPTION bytes (Lab <c>setResource</c> upload).</summary>
    public const string DescriptionSha256Hex =
        "8e1d0b21f6d7d554683e341d47d57aa50768a81679d9846c2b02306dfefafd76";

    public const int DescriptionSizeBytes = 92_085;

    public static readonly IReadOnlyList<int> MinimalModelIds =
        [ModelSource, ModelArtist, ModelAlbumOrTitle, ModelTitle];

    public static readonly IReadOnlyList<int> MinimalEventIds =
        [EventMultimediaInfo, EventStatusbar];

    public static readonly IReadOnlyList<int> MinimalActionIds =
        [ActionCombined, ActionRa];

    public static bool IsSpineModel(int modelId) =>
        modelId is ModelSource or ModelArtist or ModelAlbumOrTitle or ModelTitle
            or ModelCurrentTime or ModelElapsingTime or ModelProgressGauge
            or ModelPlaybackProgress or ModelPlaylist;
}
