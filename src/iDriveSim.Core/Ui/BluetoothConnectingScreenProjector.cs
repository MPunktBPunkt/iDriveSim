using iDriveSim.Core.Evidence;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// FIELD: <c>Pictures/bluetooth-verbindung-wird-aufgbaut.jpg</c>.
/// Press BT peer in Media/Radio → HU starts automatic pairing.
/// </summary>
public static class BluetoothConnectingScreenProjector
{
    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var peer = state.Media.PairingPeerLabel ?? "Bluetooth";
        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.MediaSources;

        return new ScreenModel(
            Id: ScreenIds.BluetoothConnecting,
            Title: "Verbindung über Bluetooth",
            Layout: "dialog",
            ParentScreenId: parent,
            Items:
            [
                new MenuItem(
                    Id: "bt.status",
                    Label: "Verbindung wird aufgebaut...",
                    Type: "status",
                    Enabled: true,
                    Selectable: false,
                    SecondaryLabel: peer,
                    Evidence: EvidenceMetadata.Field(
                        "Pictures/bluetooth-verbindung-wird-aufgbaut.jpg",
                        notes: "Auto-pair dialog")),
                new MenuItem(
                    Id: "bt.cancel",
                    Label: "Abbrechen",
                    Type: "action",
                    Enabled: true,
                    Selectable: true,
                    Status: "focused",
                    Evidence: EvidenceMetadata.Field(
                        "Pictures/bluetooth-verbindung-wird-aufgbaut.jpg",
                        notes: "Cancel pairing"))
            ],
            SelectedItemId: "bt.cancel",
            Subtitle: peer,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(
                "Pictures/bluetooth-verbindung-wird-aufgbaut.jpg",
                notes: "Press BT device → automatic coupling by HU"));
    }
}
