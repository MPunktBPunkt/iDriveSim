using iDriveSim.Core.Evidence;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>Projects <c>communication.root</c> from FIELD Kommunikation photo.</summary>
public static class CommunicationScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var items = state.Communication.Items
            .Select(entry => new MenuItem(
                Id: entry.Id,
                Label: entry.Label,
                Type: "menu",
                Enabled: entry.Enabled,
                Selectable: entry.Selectable,
                Icon: entry.Icon,
                Evidence: entry.Evidence))
            .ToList();

        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.HomeTiles;

        // Photo status pill can show active media source name (e.g. Spotify); lab uses NowPlaying header if any.
        var status = state.Media.NowPlaying?.HeaderTitle;

        return new ScreenModel(
            Id: ScreenIds.Communication,
            Title: "Kommunikation",
            Layout: "list",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: state.Navigation.SelectedItemId,
            Status: status,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(
                "Pictures/kommunikation-kontakte-menue.jpg",
                notes: "COM → Kommunikation list"));
    }
}
