using iDriveSim.Core.Evidence;
using iDriveSim.Core.Home;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>Projects horizontal home tile carousel.</summary>
public static class HomeTilesScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var tiles = state.Home.Tiles;
        var selected = state.Navigation.SelectedItemId;
        var focus = Math.Clamp(state.Navigation.FocusIndex, 0, Math.Max(tiles.Count - 1, 0));
        if (selected is null && tiles.Count > 0)
        {
            selected = tiles[focus].Id;
        }

        var items = tiles.Select(tile => new MenuItem(
                Id: tile.Id,
                Label: tile.Title,
                Type: "tile",
                Enabled: true,
                Selectable: true,
                Icon: tile.Icon,
                Status: string.Equals(tile.Id, selected, StringComparison.Ordinal) ? "focused" : null,
                SecondaryLabel: tile.Line1,
                Metadata: BuildMetadata(tile),
                Evidence: tile.Evidence))
            .ToList();

        var showLeft = focus > 0;
        var showRight = focus < tiles.Count - 1;

        return new ScreenModel(
            Id: ScreenIds.HomeTiles,
            Title: "Home",
            Layout: "tiles",
            ParentScreenId: null,
            Items: items,
            SelectedItemId: selected,
            Status: state.Media.NowPlaying?.StatusLine ?? "ANTENNE",
            NavigationHints: new ScreenNavigationHints(
                ShowBack: false,
                ShowLeft: showLeft,
                ShowRight: showRight),
            Evidence: EvidenceMetadata.Field(
                "Pictures/media-radio-kommunikation.jpg",
                notes: "MENU → home.tiles, focus Media/Radio"));
    }

    private static IReadOnlyDictionary<string, string>? BuildMetadata(HomeTile tile)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(tile.Line1)) map["line1"] = tile.Line1!;
        if (!string.IsNullOrWhiteSpace(tile.Line2)) map["line2"] = tile.Line2!;
        if (!string.IsNullOrWhiteSpace(tile.HeroText)) map["hero"] = tile.HeroText!;
        if (!string.IsNullOrWhiteSpace(tile.ArtworkTag)) map["artwork"] = tile.ArtworkTag!;
        if (!string.IsNullOrWhiteSpace(tile.Kind)) map["kind"] = tile.Kind;
        return map.Count == 0 ? null : map;
    }
}
