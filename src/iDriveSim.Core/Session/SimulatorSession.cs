namespace iDriveSim.Core.Session;

public enum SessionPhase
{
    Created,
    Connecting,
    Negotiating,
    Ready,
    Closing,
    Closed,
    Faulted
}

public sealed class SimulatorSession
{
    public SimulatorSession(string id)
    {
        Id = id;
        CreatedAt = DateTimeOffset.UtcNow;
        Phase = SessionPhase.Created;
    }

    public string Id { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public SessionPhase Phase { get; set; }
    public string? TransportName { get; set; }
    public string? PeerLabel { get; set; }
    public string? LastError { get; set; }

    public void MarkConnecting(string transport)
    {
        TransportName = transport;
        Phase = SessionPhase.Connecting;
    }

    public void MarkNegotiating()
    {
        Phase = SessionPhase.Negotiating;
        ConnectedAt ??= DateTimeOffset.UtcNow;
    }

    public void MarkReady()
    {
        Phase = SessionPhase.Ready;
        ConnectedAt ??= DateTimeOffset.UtcNow;
    }

    public void MarkClosed(string? error = null)
    {
        Phase = error is null ? SessionPhase.Closed : SessionPhase.Faulted;
        LastError = error;
        ClosedAt = DateTimeOffset.UtcNow;
    }
}
