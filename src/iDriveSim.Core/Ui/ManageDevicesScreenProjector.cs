using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// FIELD: <c>Pictures/mobile-geraete-neues-geraet-verbinden.jpg</c> —
/// Neues Gerät verbinden, connected peer, Bekannte Geräte, known peers.
/// </summary>
public static class ManageDevicesScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var devices = state.Media.Devices ?? FakeManageDevicesProvider.CreateDevices();

        var items = devices.Select(d =>
        {
            var meta = new Dictionary<string, string>();
            if (d.CapPhone)
            {
                meta["capPhone"] = "1";
            }

            if (d.CapMusic)
            {
                meta["capMusic"] = "1";
            }

            if (d.CapScreen)
            {
                meta["capScreen"] = "1";
            }

            return new MenuItem(
                Id: d.Id,
                Label: d.Label,
                Type: d.Role,
                Enabled: d.Enabled,
                Selectable: d.Selectable,
                Status: d.Role == "connected" ? "connected" : null,
                Icon: d.Role switch
                {
                    "action" => "bluetooth",
                    "section" => null,
                    _ => "bluetooth-music"
                },
                Metadata: meta.Count > 0 ? meta : null,
                Evidence: d.Evidence);
        }).ToList();

        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.MediaSources;

        return new ScreenModel(
            Id: ScreenIds.MediaDevices,
            Title: "Mobile Geräte",
            Layout: "list",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: state.Navigation.SelectedItemId,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(
                "Pictures/mobile-geraete-neues-geraet-verbinden.jpg",
                notes: "Mobile Geräte verwalten → Neues Gerät / connected / Bekannte Geräte"));
    }
}
