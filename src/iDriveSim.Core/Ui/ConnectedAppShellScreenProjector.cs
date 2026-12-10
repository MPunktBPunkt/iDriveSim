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
        new("youtube.nav.wait", "Warte auf das Menü vom Handy", "youtube")
    ];

    public static IReadOnlyList<NavSpec> BluetoothNav { get; } =
    [
        new("bluetooth.nav.devices", "Geräte", "bluetooth"),
        new("bluetooth.nav.now", "Wiedergabe", "note"),
        new("bluetooth.nav.settings", "Einstellungen", "customize"),
        new("bluetooth.nav.back", "Zurück", "default")
    ];

    public static IReadOnlyList<NavSpec> PhoneAppNav { get; } =
    [
        new("phone.app.now", "Wiedergabe", "note"),
        new("phone.app.back", "Zurück", "default")
    ];

    /// <summary>FIELD audible-apps-menue.jpg / audible-now-playing.jpg. No shuffle row.</summary>
    public static IReadOnlyList<NavSpec> AudibleNav { get; } =
    [
        new("audible.nav.apps", "Apps", "apps"),
        new("audible.nav.browse", "Durchsuchen", "search"),
        new("audible.nav.now", "Aktuelle Wiedergabe", "note"),
        new("audible.nav.actions", "Aktionen", "broadcast"),
        new("audible.nav.prev", "Zurück", "skip-back"),
        new("audible.nav.next", "Nächster", "skip-forward")
    ];

    public static NowPlayingInfo AudiblePhotoTrack { get; } = new(
        FakeMediaSourceProvider.AudibleId,
        "Audible",
        Artist: "Kapitel 32",
        TrackTitle: "Spanisch ganz leicht:",
        Position: "2:46",
        Duration: "10:36",
        Progress: 166d / 636d,
        Evidence: EvidenceMetadata.Field(
            "Pictures/audible-now-playing.jpg",
            notes: "Audible Now Playing, Kapitel 32"));

    public static ScreenModel Project(
        HuRuntimeState state,
        string screenId,
        string title,
        string status,
        IReadOnlyList<NavSpec> nav,
        string defaultNavId,
        EvidenceMetadata evidence,
        NowPlayingInfo? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var np = state.Media.NowPlaying;
        if (np is not null && !BelongsToThisApp(np, title) && !UsesSharedMusicSpine(title, np))
        {
            np = null;
        }

        np ??= fallback;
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

    private static bool BelongsToThisApp(NowPlayingInfo np, string title)
    {
        if (string.Equals(np.HeaderTitle, title, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrEmpty(np.SourceId) || string.IsNullOrEmpty(title))
        {
            return false;
        }

        var token = title.ToLowerInvariant().Replace(' ', '-');
        return np.SourceId.Contains(token, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// AAIdrive writes the playing audiobook or YouTube video into the shared music spine
    /// (Handy-Musik), not into an app-specific source id. The home tile already shows that spine.
    /// </summary>
    private static bool UsesSharedMusicSpine(string title, NowPlayingInfo np) =>
        (string.Equals(title, "Audible", StringComparison.OrdinalIgnoreCase)
            || string.Equals(title, "YouTube", StringComparison.OrdinalIgnoreCase))
        && (np.SourceId.StartsWith("app.", StringComparison.Ordinal)
            || string.Equals(np.HeaderTitle, "Handy-Musik", StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<(string Id, bool Enabled, bool Selectable)> SelectableNav(
        IReadOnlyList<NavSpec> nav) =>
        nav.Select(n => (n.Id, true, true)).ToList();
}
