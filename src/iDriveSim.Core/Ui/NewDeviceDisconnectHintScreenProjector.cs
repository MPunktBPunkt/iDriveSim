using iDriveSim.Core.Evidence;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>
/// FIELD: <c>Pictures/neues-geraet-hinweis-alle-trennen.jpg</c> —
/// warning before pairing an unknown device.
/// </summary>
public static class NewDeviceDisconnectHintScreenProjector
{
    public const string OkId = "device.new.ok";

    public static ScreenModel Project(HuRuntimeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var parent = state.Navigation.Stack.Count > 0
            ? state.Navigation.Stack[^1]
            : ScreenIds.MediaDevices;

        return new ScreenModel(
            Id: ScreenIds.BluetoothNewDeviceHint,
            Title: "Neues Gerät verbinden",
            Layout: "dialog",
            ParentScreenId: parent,
            Items:
            [
                new MenuItem(
                    Id: "device.new.hint",
                    Label: "Während ein neues Gerät hinzugefügt wird, werden vorübergehend alle Geräte getrennt.",
                    Type: "status",
                    Enabled: true,
                    Selectable: false,
                    Evidence: EvidenceMetadata.Field(
                        "Pictures/neues-geraet-hinweis-alle-trennen.jpg",
                        notes: "Disconnect-all warning")),
                new MenuItem(
                    Id: OkId,
                    Label: "OK",
                    Type: "action",
                    Enabled: true,
                    Selectable: true,
                    Status: "focused",
                    Evidence: EvidenceMetadata.Field(
                        "Pictures/neues-geraet-hinweis-alle-trennen.jpg",
                        notes: "OK dismisses hint"))
            ],
            SelectedItemId: OkId,
            Subtitle: "Funktion auswählen",
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(
                "Pictures/neues-geraet-hinweis-alle-trennen.jpg",
                notes: "Press Neues Gerät verbinden → disconnect hint"));
    }
}
