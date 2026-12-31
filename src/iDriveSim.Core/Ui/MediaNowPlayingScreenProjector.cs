using iDriveSim.Core.Evidence;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// Projects now-playing / metadata view (header = source or BT device name).
/// Layout from <c>Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg</c>.
/// </summary>
public static class MediaNowPlayingScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var np = state.Media.NowPlaying
            ?? throw new InvalidOperationException("NowPlaying required for media.now-playing projection.");

        var items = new List<MenuItem>();
        if (!string.IsNullOrWhiteSpace(np.TrackTitle))
        {
            items.Add(new MenuItem(
                Id: "now-playing.track",
                Label: np.TrackTitle,
                Type: "track",
                Enabled: true,
                Selectable: false,
                Status: np.ArtworkTag,
                SecondaryLabel: np.Artist,
                Metadata: np.ArtworkMetadata(HuRuntime.DisplayFor(state)),
                Evidence: np.Evidence));
        }

        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.MediaSources;

        return new ScreenModel(
            Id: ScreenIds.MediaNowPlaying,
            Title: np.HeaderTitle,
            Layout: "now-playing",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: null,
            Subtitle: np.Artist,
            Status: np.StatusLine,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: np.Evidence ?? EvidenceMetadata.Field(
                "Pictures/fm-antenne-fergie-big-girls-dont-cry.jpg",
                notes: "Metadata / now-playing layout"));
    }
}
