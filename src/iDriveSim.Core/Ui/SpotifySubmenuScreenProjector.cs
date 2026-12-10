using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// Spotify left-menu detail lists. FIELD labels; body from live AM catalog / NP when present,
/// otherwise explicit lab placeholders (not empty).
/// </summary>
public static class SpotifySubmenuScreenProjector
{
    private static readonly EvidenceMetadata FieldEvidence = EvidenceMetadata.Field(
        "Pictures/spotify-apps-menue.jpg",
        notes: "Spotify sub-nav (FIELD labels; wire browse/list Partial)");

    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Navigation.CurrentScreenId switch
        {
            ScreenIds.SpotifyApps => ProjectApps(state),
            ScreenIds.SpotifyBrowse => ProjectBrowse(state),
            ScreenIds.SpotifyActions => ProjectActions(state),
            ScreenIds.SpotifyShuffle => ProjectShuffle(state),
            _ => throw new InvalidOperationException(
                $"Not a Spotify submenu: {state.Navigation.CurrentScreenId}")
        };
    }

    public static IReadOnlyList<MenuItem> ListEntries(HuRuntimeState state) =>
        Project(state).Items;

    private static ScreenModel ProjectApps(HuRuntimeState state)
    {
        // Prefer live/phone AM apps already merged into Media.Sources (app.* ids).
        var apps = state.Media.Sources
            .Where(s => s.Id.StartsWith("app.", StringComparison.Ordinal)
                        || s.Id is FakeMediaSourceProvider.ScreenMirroringId
                            or FakeMediaSourceProvider.BluetoothId
                            or FakeMediaSourceProvider.YoutubeId
                            or FakeMediaSourceProvider.SpotifyId)
            .Select(s => new MenuItem(
                s.Id,
                s.Label,
                "app",
                s.Enabled,
                true,
                Icon: s.Icon,
                Evidence: s.Evidence ?? FieldEvidence))
            .ToList();

        if (apps.Count == 0)
        {
            apps =
            [
                new("spotify.apps.empty", "Keine AM-Apps vom Phone", "meta", true, false,
                    Evidence: FieldEvidence),
                new("spotify.apps.hint", "Warte auf am_registerApp…", "meta", true, false,
                    Evidence: FieldEvidence)
            ];
        }

        return ListScreen(ScreenIds.SpotifyApps, "Apps", apps, state);
    }

    private static ScreenModel ProjectBrowse(HuRuntimeState state)
    {
        var live = PhoneMusicMenus.PageScreen(
            state, ScreenIds.SpotifyBrowse, "browse", "Durchsuchen", ScreenIds.SpotifyNowPlaying);
        if (live is not null)
        {
            return live;
        }

        var np = state.Media.NowPlaying;
        var items = new List<MenuItem>
        {
            new("spotify.browse.library", "Mediathek", "nav", true, true, Icon: "note",
                Evidence: FieldEvidence),
            new("spotify.browse.playlists", "Playlists", "nav", true, true, Icon: "note",
                Evidence: FieldEvidence),
            new("spotify.browse.albums", "Alben", "nav", true, true, Icon: "disc",
                Evidence: FieldEvidence),
            new("spotify.browse.artists", "Interpreten", "nav", true, true, Icon: "artist",
                Evidence: FieldEvidence),
        };
        if (np?.Artist is not null)
        {
            items.Insert(0, new(
                "spotify.browse.current-artist",
                np.Artist,
                "meta-artist",
                true,
                false,
                SecondaryLabel: "Aktuell",
                Icon: "artist",
                Evidence: np.Evidence ?? FieldEvidence));
        }

        items.Add(new(
            "spotify.browse.wire",
            "RHMI-Listen (458) noch nicht verdrahtet",
            "meta",
            true,
            false,
            Evidence: EvidenceMetadata.Unknown("Music raListModel browse Partial")));

        return ListScreen(ScreenIds.SpotifyBrowse, "Durchsuchen", items, state);
    }

    private static ScreenModel ProjectActions(HuRuntimeState state)
    {
        var live = PhoneMusicMenus.PageScreen(
            state, ScreenIds.SpotifyActions, "actions", "Aktionen", ScreenIds.SpotifyNowPlaying);
        if (live is not null)
        {
            return live;
        }

        var np = state.Media.NowPlaying;
        var items = new List<MenuItem>
        {
            new("spotify.action.play-pause", "Play / Pause", "action", true, true, Icon: "note",
                Evidence: FieldEvidence),
            new("spotify.action.next", "Nächster Titel", "action", true, true, Icon: "default",
                Evidence: FieldEvidence),
            new("spotify.action.prev", "Vorheriger Titel", "action", true, true, Icon: "default",
                Evidence: FieldEvidence),
            new("spotify.action.wire", "Actions 336/248 — Live-Ack offen", "meta", true, false,
                Evidence: EvidenceMetadata.Measured(
                    "LAB_HOME_LIVE_DEEP_20261121",
                    0.9,
                    "TX ok, 0 rhmi_ackActionEvent on live AAIdrive")),
        };
        if (np?.TrackTitle is not null)
        {
            items.Insert(0, new(
                "spotify.action.now",
                np.TrackTitle,
                "meta-track",
                true,
                false,
                SecondaryLabel: np.Artist,
                Icon: "track",
                Evidence: np.Evidence ?? FieldEvidence));
        }

        return ListScreen(ScreenIds.SpotifyActions, "Aktionen", items, state);
    }

    private static ScreenModel ProjectShuffle(HuRuntimeState state)
    {
        var items = new List<MenuItem>
        {
            new("spotify.shuffle.on", "Zufallswiedergabe ein", "action", true, true, Icon: "default",
                Evidence: FieldEvidence),
            new("spotify.shuffle.off", "Zufallswiedergabe aus", "action", true, true, Icon: "default",
                Evidence: FieldEvidence),
            new("spotify.shuffle.wire", "Kein Wire-Toggle verdrahtet", "meta", true, false,
                Evidence: EvidenceMetadata.Unknown("Shuffle property Partial")),
        };
        return ListScreen(ScreenIds.SpotifyShuffle, "Zufallswiedergabe", items, state);
    }

    private static ScreenModel ListScreen(
        string id,
        string title,
        IReadOnlyList<MenuItem> items,
        HuRuntimeState state)
    {
        var selectable = items.Where(i => i.Selectable).Select(i => i.Id).ToList();
        var selected = state.Navigation.SelectedItemId;
        if (selected is null || items.All(i => i.Id != selected))
        {
            selected = selectable.FirstOrDefault() ?? items.FirstOrDefault()?.Id;
        }

        return new ScreenModel(
            Id: id,
            Title: title,
            Layout: "list",
            ParentScreenId: ScreenIds.SpotifyNowPlaying,
            Items: items,
            SelectedItemId: selected,
            Status: "Spotify",
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: FieldEvidence);
    }
}
