using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;
using static iDriveSim.Core.Media.NowPlayingDisplayMode;

namespace iDriveSim.Core.Ui;

/// <summary>
/// FIELD Spotify shell: left text menu + Now Playing
/// (<c>Pictures/spotify-apps-menue.jpg</c>, <c>spotify-now-playing-…</c>).
/// Wire fills artist/title via Handle-23 models 445–447; menu labels are FIELD.
/// </summary>
public static class SpotifyNowPlayingScreenProjector
{
    public const string NavApps = "spotify.nav.apps";
    public const string NavBrowse = "spotify.nav.browse";
    public const string NavNowPlaying = "spotify.nav.now-playing";
    public const string NavActions = "spotify.nav.actions";
    public const string NavShuffle = "spotify.nav.shuffle";
    public const string NavBack = "spotify.nav.back";

    private static readonly EvidenceMetadata FieldEvidence = EvidenceMetadata.Field(
        "Pictures/spotify-apps-menue.jpg",
        notes: "Left text menu + Now Playing (Operator FIELD Spotify shell)");

    public static IReadOnlyList<MenuItem> CreateNavItems(NowPlayingInfo? np, NowPlayingDisplayMode display = Cover)
    {
        var trackEvidence = np?.Evidence ?? FieldEvidence;
        return
        [
            new(NavApps, "Apps", "nav", true, true, Icon: "apps", Evidence: FieldEvidence),
            new(NavBrowse, "Durchsuchen", "nav", true, true, Icon: "search", Evidence: FieldEvidence),
            new(NavNowPlaying, "Aktuelle Wiedergabe", "nav", true, true, Icon: "note", Evidence: FieldEvidence),
            new(NavActions, "Aktionen", "nav", true, true, Icon: "broadcast", Evidence: FieldEvidence),
            new(NavShuffle, "Zufallswiedergabe", "nav", true, true, Icon: "shuffle", Evidence: FieldEvidence),
            new(NavBack, "Zurück", "nav", true, true, Icon: "back", Evidence: FieldEvidence),
            new(
                "spotify.track",
                np?.TrackTitle ?? "Warte auf Metadaten…",
                "track",
                true,
                false,
                Status: np?.ArtworkTag,
                SecondaryLabel: np?.Artist,
                Metadata: np?.ArtworkMetadata(display),
                Evidence: trackEvidence)
        ];
    }

    public static ScreenModel Project(HuRuntimeState state, IReadOnlyList<MenuItem>? nav = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var np = state.Media.NowPlaying;
        var display = HuRuntime.DisplayFor(state);
        var items = nav ?? CreateNavItems(np, display);
        if (nav is not null)
        {
            items = items.Concat(CreateNavItems(np, display).Where(item => item.Type == "track")).ToList();
        }

        var selected = state.Navigation.SelectedItemId;
        if (string.IsNullOrEmpty(selected) || items.All(item => item.Id != selected))
        {
            selected = nav?.FirstOrDefault(item => PhoneMusicMenus.Role(item.Id) == "now")?.Id
                ?? NavNowPlaying;
        }

        return new ScreenModel(
            Id: ScreenIds.SpotifyNowPlaying,
            Title: "Spotify",
            Layout: "app-shell",
            ParentScreenId: ScreenIds.MediaSources,
            Items: items,
            SelectedItemId: selected,
            Subtitle: np?.Artist,
            Status: "Spotify",
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: np?.Evidence ?? FieldEvidence);
    }
}
