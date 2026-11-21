namespace iDriveSim.Bcl.Etch;

/// <summary>
/// iDriveSim operating modes after B3 Gate B closure.
/// Observed log behaviour ≠ required HU behaviour — keep modes separate.
/// </summary>
public enum SimulatorMode
{
    /// <summary>Legacy lab HU: AcceptAny SAS + void RHMI/AM acks (default).</summary>
    LabStub = 0,

    /// <summary>Replay exact observed B3 counters / semantic events (regression).</summary>
    TraceReplay = 1,

    /// <summary>Rebuild MusicState / RHMIState from semantic setData/setProperty.</summary>
    StateReplay = 2,

    /// <summary>State + input → expected Etch/RHMI outputs (NP spine behavioural model).</summary>
    BehavioralSim = 3,
}
