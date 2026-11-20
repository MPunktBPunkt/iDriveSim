using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// FM senderliste: artist + song rows, then receivable stations.
/// FIELD: <c>Pictures/fm-senderliste-antenne-breakfast-at-tiffanys.jpg</c>.
/// </summary>
public static class FmStationListScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var np = state.Media.NowPlaying;
        var stations = state.Media.FmStations ?? Array.Empty<RadioStation>();
        var items = new List<MenuItem>();

        if (!string.IsNullOrWhiteSpace(np?.Artist))
        {
            items.Add(new MenuItem(
                Id: "fm.meta.artist",
                Label: np.Artist,
                Type: "meta-artist",
                Enabled: true,
                Selectable: false,
                Icon: "artist",
                Evidence: np.Evidence));
        }

        if (!string.IsNullOrWhiteSpace(np?.TrackTitle))
        {
            items.Add(new MenuItem(
                Id: "fm.meta.track",
                Label: np.TrackTitle,
                Type: "meta-track",
                Enabled: true,
                Selectable: false,
                Icon: "track",
                Evidence: np.Evidence));
        }

        foreach (var station in stations)
        {
            items.Add(new MenuItem(
                Id: station.Id,
                Label: station.Label,
                Type: "station",
                Enabled: true,
                Selectable: true,
                Status: string.Equals(station.Id, state.Media.ActiveStationId, StringComparison.Ordinal)
                    ? "active"
                    : null,
                Icon: station.Favorite ? "star-plus" : null,
                Evidence: station.Evidence));
        }

        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.MediaSources;

        return new ScreenModel(
            Id: ScreenIds.MediaFmStations,
            Title: np?.HeaderTitle ?? "FM",
            Layout: "list",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: state.Navigation.SelectedItemId,
            Status: np?.StatusLine,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(
                "Pictures/fm-senderliste-antenne-breakfast-at-tiffanys.jpg",
                notes: "FM Press → artist/song + station list"));
    }
}
