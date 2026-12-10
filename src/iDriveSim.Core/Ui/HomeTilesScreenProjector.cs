using iDriveSim.Core.Evidence;
using iDriveSim.Core.Home;
using iDriveSim.Core.Media;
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

        var nowPlaying = state.Media.NowPlaying;
        var items = tiles.Select(tile => ProjectTile(tile, selected, nowPlaying)).ToList();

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

    private static MenuItem ProjectTile(HomeTile tile, string? selected, NowPlayingInfo? nowPlaying)
    {
        var line1 = tile.Line1;
        var line2 = tile.Line2;
        var artwork = tile.ArtworkTag;
        string? artworkUrl = null;
        if (tile.Kind == "media"
            && nowPlaying is not null
            && (!string.IsNullOrWhiteSpace(nowPlaying.Artist) || !string.IsNullOrWhiteSpace(nowPlaying.TrackTitle)))
        {
            if (!string.IsNullOrWhiteSpace(nowPlaying.Artist)) line1 = nowPlaying.Artist;
            if (!string.IsNullOrWhiteSpace(nowPlaying.TrackTitle)) line2 = nowPlaying.TrackTitle;
            artworkUrl = string.IsNullOrWhiteSpace(nowPlaying.ArtworkUrl) ? null : nowPlaying.ArtworkUrl;
            artwork = null;
        }

        return new MenuItem(
            Id: tile.Id,
            Label: tile.Title,
            Type: "tile",
            Enabled: true,
            Selectable: true,
            Icon: tile.Icon,
            Status: string.Equals(tile.Id, selected, StringComparison.Ordinal) ? "focused" : null,
            SecondaryLabel: line1,
            Metadata: BuildMetadata(tile, line1, line2, artwork, artworkUrl),
            Evidence: tile.Evidence);
    }

    private static IReadOnlyDictionary<string, string>? BuildMetadata(
        HomeTile tile,
        string? line1,
        string? line2,
        string? artwork,
        string? artworkUrl)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(line1)) map["line1"] = line1!;
        if (!string.IsNullOrWhiteSpace(line2)) map["line2"] = line2!;
        if (!string.IsNullOrWhiteSpace(tile.HeroText)) map["hero"] = tile.HeroText!;
        if (!string.IsNullOrWhiteSpace(artwork)) map["artwork"] = artwork!;
        if (!string.IsNullOrWhiteSpace(artworkUrl)) map["artworkUrl"] = artworkUrl!;
        if (!string.IsNullOrWhiteSpace(tile.Kind)) map["kind"] = tile.Kind;
        return map.Count == 0 ? null : map;
    }
}
