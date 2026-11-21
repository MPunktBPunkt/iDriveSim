namespace iDriveSim.Core.Runtime;

/// <summary>
/// Optional real BT pairing driver. When <see cref="IsEnabled"/>, HuRuntime skips the
/// Nearby timer stub and waits for <see cref="ControllerAction.BluetoothPairingContinue"/> /
/// <see cref="ControllerAction.BluetoothPairingFailed"/>.
/// </summary>
public interface IBluetoothPairingBackend
{
    bool IsEnabled { get; }

    /// <summary>Start ACL + session connect for a catalog peer (id like <c>source.oneplus-12</c>).</summary>
    void BeginConnect(string peerId, string peerLabel);

    /// <summary>Abort in-flight connect (user Back / Abbrechen).</summary>
    void CancelConnect();
}
