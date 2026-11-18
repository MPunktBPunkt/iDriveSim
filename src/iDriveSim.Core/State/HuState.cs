namespace iDriveSim.Core.State;

public enum HuState
{
    Boot,
    Idle,
    BluetoothDiscoverable,
    BluetoothConnected,
    SessionNegotiating,
    BclReady,
    ConnectedApps,
    Media,
    Phone,
    Navigation,
    Error,
    Shutdown
}
