namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Music E2E behavioural phases (Field B3 contract).
/// Distinct from wire method names — see <c>F20_CONNECTED_MUSIC_BEHAVIORAL_CONTRACT.md</c>.
/// </summary>
public enum MusicSessionPhase
{
    Idle = 0,
    Authenticated,
    RhmiReady,
    MusicCreated,
    MusicInitialized,
    MusicDataReady,
    MusicEntry,
    AvConnected,
    PlayRequested,
    /// <summary>Terminal holding state: control plane done, audio not claimed.</summary>
    AudioUnknown,
    AuthRejected,
    AvConnectionDenied,
}

/// <summary>AV control-plane FSM. Never equates PLAY with audible audio.</summary>
public enum AvControlState
{
    Idle = 0,
    Created,
    ConnectionRequested,
    Connected,
    PlayRequested,
    /// <summary>playerStateChanged(PLAY) observed — audio still UNKNOWN.</summary>
    PlayingUnknown,
    Stopped,
    ConnectionDenied,
}

/// <summary>Dual-plane audio status — evidence-first; default Unknown.</summary>
public enum AudioPlaneStatus
{
    Unknown = 0,
    Observed,
    NotObserved,
}

/// <summary>Snapshot of Music E2E behavioural planes.</summary>
public sealed record MusicE2eSnapshot(
    MusicSessionPhase Phase,
    AvControlState Av,
    AudioPlaneStatus Audio,
    bool MusicEntryTriggered,
    bool AvSetupFollows,
    bool PlaylistPathTriggered,
    bool PlayerStateObserved,
    int? AvHandle);
