namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Frozen Handle-23 Music Now-Playing spine from B3 Field ∩ DESCRIPTION.
/// Source: FIELD_B3_GATEB_20261121T112446Z / HANDLE23_CORRELATION.
/// </summary>
public static class MusicRhmiSpine
{
    private static readonly Lazy<HuActionMap> LayoutActions =
        new(static () => HuActionMap.LoadMusicLayout());

    public static HuActionMap Actions => LayoutActions.Value;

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
    /// <summary>Cover JPEG model — Field FACT when present; optional in lab NP.</summary>
    public const int ModelCover = 456;
    /// <summary>Album art small (<c>albumArtSmall</c> in ID5 shell bindings).</summary>
    public const int ModelAlbumArtSmall = 455;
    /// <summary>Statusbar / provider text — Field FACT when present; optional.</summary>
    public const int ModelStatusbarText = 655;

    public const int EventMultimediaInfo = 660;
    public const int EventStatusbar = 661;

    /// <summary>Wire FACT; Music Entry / AV setup behavioural effect (name = INFERENCE).</summary>
    public const int ActionCombined = 336;
    /// <summary>Wire FACT; Apps/Toolbar → Event 660 playlist-related path (separate from 336).</summary>
    public const int ActionRa = 248;

    /// <summary>DESCRIPTION combinedAction id for Music entry (wire raAction is <see cref="ActionCombined"/>).</summary>
    public const int ActionEntryCombinedDescriptor = 335;

    /// <summary>Map RHMI DESCRIPTION action ids to wire <c>rhmi_onActionEvent</c> actionId.</summary>
    /// <summary>Wire action for controller press (not mark/select).</summary>
    public static int? WireActionFromDescription(int? action, int? selectAction, string componentKind) =>
        HuActionMap.ResolvePressWire(Actions.CombinedLookup(), action, componentKind);

    public static int? WireSelectActionFromDescription(int componentId, int? selectAction) =>
        Actions.TryGet(componentId, out var row) && row.SelectWireActionId is int select
            ? select
            : selectAction;

    /// <summary>Toolbar role fallback when DESCRIPTION actions are not parsed yet.</summary>
    public static int? WireActionFromToolbarRole(string role) =>
        role switch
        {
            "apps" => ActionRa,
            "now" => ActionCombined,
            _ => null,
        };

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

    /// <summary>Audio-toolbar icon slots (State 24) — <c>IMAGEID</c> only on F20.</summary>
    public static bool IsToolbarImageIdModel(int modelId) =>
        modelId is 465 or 467 or 469 or 471 or 473 or 475;

    public static bool IsSpineModel(int modelId) =>
        modelId is ModelSource or ModelArtist or ModelAlbumOrTitle or ModelTitle
            or ModelCurrentTime or ModelElapsingTime or ModelProgressGauge
            or ModelPlaybackProgress or ModelPlaylist or ModelCover or ModelAlbumArtSmall
            or ModelStatusbarText;
}
