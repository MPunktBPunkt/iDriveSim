using iDriveSim.Core.Evidence;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// Projects <see cref="HuRuntimeState"/> into a list ScreenModel for media.sources.
/// Active source → MenuItem.Status = "active"; selection → ScreenModel.SelectedItemId.
/// </summary>
public static class MediaSourcesScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var items = state.Media.Sources
            .Select(source => new MenuItem(
                Id: source.Id,
                Label: source.Label,
                Type: source.Kind,
                Enabled: source.Enabled,
                Selectable: source.Selectable,
                Status: string.Equals(source.Id, state.Media.ActiveSourceId, StringComparison.Ordinal)
                    ? "active"
                    : null,
                Icon: source.Icon,
                Evidence: source.Evidence))
            .ToList();

        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : null;

        return new ScreenModel(
            Id: ScreenIds.MediaSources,
            Title: "Media/Radio",
            Layout: "list",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: state.Navigation.SelectedItemId,
            NavigationHints: new ScreenNavigationHints(ShowBack: parent is not null),
            Evidence: EvidenceMetadata.Field(
                "Pictures/media-radio-geraete-und-menu.jpg",
                notes: "Projected lab Media/Radio list (sources + menu footer)"));
    }
}
