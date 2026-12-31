namespace iDriveSim.Bcl.Etch;

/// <summary>
/// ID5 Basic/PiDrive shell vs navigation states (F20 #043, flow 30.12.2026).
/// Shell <c>setData</c> on models 447/445/456/455 in nav states 11/16/18 → wire MISSING (void, no apply).
/// </summary>
public static class BasicId5ShellModels
{
    public const int StateNowPlaying = 24;
    public const int StateSources = 11;
    public const int StateMediaBrowse = 16;
    public const int StateActions = 18;

    public const int ModelAppSwitcher = 515;
    public const int ModelMediaBrowse = 554;
    public const int ModelActionsList = 570;

    public static readonly IReadOnlySet<int> ShellTextAndImageModels = new HashSet<int>
    {
        MusicRhmiSpine.ModelTitle,
        MusicRhmiSpine.ModelArtist,
        MusicRhmiSpine.ModelCover,
        MusicRhmiSpine.ModelAlbumArtSmall,
    };

    public static readonly IReadOnlySet<int> ListModels = new HashSet<int>
    {
        ModelAppSwitcher,
        ModelMediaBrowse,
        ModelActionsList,
        MusicRhmiSpine.ModelPlaylist,
    };

    public static readonly IReadOnlySet<int> NavigationAudioStates = new HashSet<int>
    {
        StateSources,
        StateMediaBrowse,
        StateActions,
    };

    public static bool IsShellOnlyModel(int modelId) => ShellTextAndImageModels.Contains(modelId);

    public static bool IsNavigationState(int audioHmiState) => NavigationAudioStates.Contains(audioHmiState);

    public static bool ShouldTreatSetDataAsMissing(int audioHmiState, int modelId) =>
        IsNavigationState(audioHmiState) && IsShellOnlyModel(modelId);
}