using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

public static class PhoneMusicScreenProjector
{
    public const string ListId = "phone.nav.list";
    public const string TrackId = "phone.track";

    public static ScreenModel Project(HuRuntimeState state)
    {
        var music = state.Media.NowPlaying;
        var selected = state.Navigation.SelectedItemId;
        if (selected is not (ListId or TrackId))
        {
            selected = TrackId;
        }

        var display = HuRuntime.DisplayFor(state);
        var onTrack = selected == TrackId;
        var items = new MenuItem[]
        {
            new(ListId, "Liste", "nav", true, true),
            new(
                TrackId,
                music?.TrackTitle ?? "",
                "track",
                true,
                true,
                SecondaryLabel: music?.Artist,
                Metadata: music?.ArtworkMetadata(display),
                Evidence: music?.Evidence)
        };
        return new ScreenModel(
            Id: ScreenIds.PhoneMusic,
            Title: music?.HeaderTitle ?? "Handy-Musik",
            Layout: onTrack ? "now-playing" : "list",
            ParentScreenId: ScreenIds.MediaSources,
            Items: items,
            SelectedItemId: selected,
            Subtitle: music?.Artist,
            Status: music?.StatusLine,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: music?.Evidence);
    }

    public static ScreenModel ProjectPlaylist(HuRuntimeState state)
    {
        var music = state.Media.NowPlaying;
        var rows = music?.MenuRows ?? Array.Empty<string>();
        var items = rows
            .Select((label, index) => new MenuItem($"row-{index}", label, "item", true, true))
            .ToList();
        var selected = state.Navigation.SelectedItemId;
        if (items.All(item => item.Id != selected))
        {
            selected = items.FirstOrDefault()?.Id;
        }

        return new ScreenModel(
            Id: ScreenIds.PhonePlaylist,
            Title: music?.HeaderTitle ?? "Liste",
            Layout: "list",
            ParentScreenId: ScreenIds.PhoneMusic,
            Items: items,
            SelectedItemId: selected,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: music?.Evidence);
    }
}
