using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// Shared AAIdrive connected-app shell: left text nav + Now Playing panel.
/// Spotify has FIELD photo evidence; YouTube/Bluetooth use the same chrome (Partial).
/// </summary>
public static class ConnectedAppShellScreenProjector
{
    public sealed record NavSpec(string Id, string Label, string Icon);

    public static IReadOnlyList<NavSpec> YoutubeNav { get; } =
    [
        new("youtube.nav.home", "Startseite", "youtube"),
        new("youtube.nav.search", "Suche", "default"),
        new("youtube.nav.now", "Wiedergabe", "note"),
        new("youtube.nav.library", "Mediathek", "disc"),
        new("youtube.nav.back", "Zurück", "default")
    ];

    public static IReadOnlyList<NavSpec> BluetoothNav { get; } =
    [
        new("bluetooth.nav.devices", "Geräte", "bluetooth"),
        new("bluetooth.nav.now", "Wiedergabe", "note"),
        new("bluetooth.nav.settings", "Einstellungen", "customize"),
        new("bluetooth.nav.back", "Zurück", "default")
    ];

    public static ScreenModel Project(
        HuRuntimeState state,
        string screenId,
        string title,
        string status,
        IReadOnlyList<NavSpec> nav,
        string defaultNavId,
        EvidenceMetadata evidence)
    {
        ArgumentNullException.ThrowIfNull(state);
        var np = state.Media.NowPlaying;
        var selected = state.Navigation.SelectedItemId;
        if (string.IsNullOrEmpty(selected) || !nav.Any(n => n.Id == selected))
        {
            selected = defaultNavId;
        }

        var items = new List<MenuItem>();
        foreach (var n in nav)
        {
            items.Add(new(n.Id, n.Label, "nav", true, true, Icon: n.Icon, Evidence: evidence));
        }

        items.Add(new(
            $"{screenId}.track",
            np?.TrackTitle ?? "Warte auf Metadaten…",
            "track",
            true,
            false,
            Status: np?.ArtworkTag,
            SecondaryLabel: np?.Artist,
            Metadata: np?.ArtworkMetadata(),
            Evidence: np?.Evidence ?? evidence));

        return new ScreenModel(
            Id: screenId,
            Title: title,
            Layout: "app-shell",
            ParentScreenId: ScreenIds.MediaSources,
            Items: items,
            SelectedItemId: selected,
            Subtitle: np?.Artist,
            Status: status,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: np?.Evidence ?? evidence);
    }

    public static IReadOnlyList<(string Id, bool Enabled, bool Selectable)> SelectableNav(
        IReadOnlyList<NavSpec> nav) =>
        nav.Select(n => (n.Id, true, true)).ToList();
}
