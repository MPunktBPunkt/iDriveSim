using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// Menus AAIdrive fills on the shared music layout: the toolbar, and the
/// Apps / Durchsuchen / Aktionen pages behind it.
/// </summary>
public static class PhoneMusicMenus
{
    public const string MusicAppId = "me.hufman.androidautoidrive.music";

    private static readonly EvidenceMetadata Evidence = EvidenceMetadata.Fact(
        "rhmi_setData music layout",
        "Beschriftungen der AAIdrive-Musikoberfläche");

    public static RhmiMenu? Toolbar(IReadOnlyList<RhmiMenu>? menus) =>
        menus?.FirstOrDefault(menu =>
            menu.Key.Contains(":toolbar:", StringComparison.Ordinal) && menu.Rows.Count > 0);

    public static RhmiMenu? Page(IReadOnlyList<RhmiMenu>? menus, string role) =>
        menus?.FirstOrDefault(menu =>
            menu.Key.EndsWith(":page:" + role, StringComparison.Ordinal) && menu.Rows.Count > 0);

    public static IReadOnlyList<ConnectedAppShellScreenProjector.NavSpec> ToolbarNav(RhmiMenu toolbar) =>
        toolbar.Rows.Select(row => new ConnectedAppShellScreenProjector.NavSpec(
            "music." + row.Id,
            row.Label,
            Icon(Role(row.Id)))).ToList();

    public static ScreenModel? PageScreen(
        HuRuntimeState state,
        string screenId,
        string role,
        string fallbackTitle,
        string parentScreenId)
    {
        var page = Page(state.Media.PhoneSession?.Menus, role);
        if (page is null)
        {
            if (state.Media.PhoneSession is null)
            {
                return null;
            }

            return List(
                state,
                screenId,
                fallbackTitle,
                parentScreenId,
                [
                    new(
                        screenId + ".wait",
                        "Warte auf die Liste vom Handy",
                        "value",
                        true,
                        false,
                        Evidence: Evidence)
                ]);
        }

        var items = page.Rows.Select(row => new MenuItem(
            screenId + ".rhmi." + row.Id,
            row.Label,
            row.Selectable ? "rhmi" : "section",
            row.Enabled,
            row.Selectable && row.Enabled,
            Evidence: Evidence)).ToList();
        return List(
            state,
            screenId,
            string.IsNullOrWhiteSpace(page.Title) ? fallbackTitle : page.Title,
            parentScreenId,
            items);
    }

    public static string? Role(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var dot = id.LastIndexOf('.');
        if (dot < 0 || dot == id.Length - 1)
        {
            return null;
        }

        var role = id[(dot + 1)..];
        return role is "apps" or "browse" or "now" or "actions" or "shuffle" or "repeat"
            or "prev" or "next" or "extra"
            ? role
            : null;
    }

    private static string Icon(string? role) => role switch
    {
        "apps" => "apps",
        "browse" => "search",
        "now" => "note",
        "actions" => "broadcast",
        "shuffle" => "shuffle",
        "prev" => "skip-back",
        "next" => "skip-forward",
        _ => "default"
    };

    private static ScreenModel List(
        HuRuntimeState state,
        string screenId,
        string title,
        string parentScreenId,
        IReadOnlyList<MenuItem> items)
    {
        var selected = state.Navigation.SelectedItemId;
        if (selected is null || items.All(item => item.Id != selected))
        {
            selected = items.FirstOrDefault(item => item.Selectable)?.Id ?? items.FirstOrDefault()?.Id;
        }

        return new ScreenModel(
            screenId,
            title,
            "list",
            parentScreenId,
            items,
            selected,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: Evidence);
    }
}
