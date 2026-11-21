using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Tests;

/// <summary>Test double: records connect requests; does not auto-complete (caller Applies Continue/Failed).</summary>
public sealed class FakeBluetoothPairingBackend : IBluetoothPairingBackend
{
    private readonly bool _enabled;

    public FakeBluetoothPairingBackend(bool enabled = true)
    {
        _enabled = enabled;
    }

    public bool IsEnabled => _enabled;
    public int BeginCount { get; private set; }
    public int CancelCount { get; private set; }
    public string? LastPeerId { get; private set; }
    public string? LastPeerLabel { get; private set; }

    public void BeginConnect(string peerId, string peerLabel)
    {
        BeginCount++;
        LastPeerId = peerId;
        LastPeerLabel = peerLabel;
    }

    public void CancelConnect() => CancelCount++;
}
