namespace iDriveSim.Core.Navigation;

/// <summary>
/// Abstract iDrive controller inputs. LongPress omitted — Evidence UNKNOWN.
/// </summary>
public enum ControllerAction
{
    RotateClockwise,
    RotateCounterClockwise,
    Press,
    Back,
    Menu,
    Media,
    Com,
    Option,
    Left,
    Right,

    /// <summary>Lab/sim: advance automatic BT pairing after connecting dialog (success).</summary>
    BluetoothPairingContinue,

    /// <summary>Lab/sim: pairing failed / peer not available → back one menu step.</summary>
    BluetoothPairingFailed,

    /// <summary>
    /// Lab/sim: AAIdrive session connected → Media/Radio catalog gains
    /// Screen Mirroring / Bluetooth / Spotify / YouTube (FIELD photo).
    /// </summary>
    AaidriveConnected,

    /// <summary>Lab/sim: AAIdrive disconnected → restore lab Media/Radio catalog.</summary>
    AaidriveDisconnected
}
