namespace iDriveSim.Bcl.Etch;

/// <summary>Last observed state before transport cleanup. No payloads or client identifiers.</summary>
public sealed record SessionDiagnostics(string Transport, string Bcl, string Etch, string Authentication,
    string Am, string Rhmi, string Cds, string Watchdog, string? ResourceClaim, string? EndReason = null)
{
    // Stopping the runner does not imply the peer closed the link.
    public SessionDiagnostics End(string reason) => this with
    {
        EndReason = reason,
        Transport = reason switch
        {
            "EOF" => "DISCONNECTED",
            "IO_ERROR" => "FAULTED",
            "READY_STOP" => Transport,
            _ => "STOPPED"
        }
    };
}

internal enum AmPhase { CREATED, HANDLER_ADDED, REGISTERED, START_SENT }
internal enum RhmiPhase
{
    CREATED, CACHE_HIT, CACHE_MISS, RESOURCE_ACCEPTED, RESOURCE_REJECTED, ALREADY_CONNECTED,
    INITIALIZED, INITIALIZE_ERROR_204
}
internal enum CdsPhase { CREATED, ACTIVE }
internal enum WatchdogPhase { IDLE, OPEN, ACTIVE, CLOSED }

/// <summary>
/// Read model, not an RPC gate. Each service advances independently on observed outcomes.
/// Closing one multiplexed source restores the most recent remaining source for each service.
/// </summary>
internal sealed class SessionProgress
{
    private readonly HashSet<ushort> _open = [];
    private readonly HashSet<ushort> _ready = [];
    private readonly Service<AmPhase> _am = new();
    private readonly Service<RhmiPhase> _rhmi = new();
    private readonly Service<CdsPhase> _cds = new();
    private bool _seen;

    private sealed class Service<T> where T : struct, Enum
    {
        private readonly Dictionary<ushort, (T Phase, long Order, string? Claim)> _states = [];
        private long _order;
        public void Set(ushort src, T phase, string? claim = null) =>
            _states[src] = (phase, ++_order, claim);
        public void Close(ushort src) => _states.Remove(src);
        public void Clear() => _states.Clear();
        public string Phase => _states.Count == 0 ? "IDLE" : _states.Values.MaxBy(v => v.Order).Phase.ToString();
        public string? Claim => _states.Count == 0 ? null : _states.Values.MaxBy(v => v.Order).Claim;
    }

    public void Open(ushort src)
    {
        _seen = true;
        _open.Add(src);
    }

    public void Ready(ushort src)
    {
        Open(src);
        _ready.Add(src);
    }

    public void Am(ushort src, AmPhase phase) => _am.Set(src, phase);
    public void Rhmi(ushort src, RhmiPhase phase, string? claim = null) => _rhmi.Set(src, phase, claim);
    public void Cds(ushort src, CdsPhase phase) => _cds.Set(src, phase);

    public void Logout()
    {
        _am.Clear();
        _rhmi.Clear();
        _cds.Clear();
    }

    public void Close(ushort src)
    {
        _open.Remove(src);
        _ready.Remove(src);
        _am.Close(src);
        _rhmi.Close(src);
        _cds.Close(src);
    }

    public SessionDiagnostics Snapshot(SasAuthState auth, BclSessionState? bcl, WatchdogPhase? watchdog)
    {
        var link = bcl switch
        {
            null => "NOT_APPLICABLE", BclSessionState.Active => "READY",
            BclSessionState.WaitInit => "WAIT_INIT", BclSessionState.WaitHandshake => "WAIT_HANDSHAKE",
            _ => "FAULTED"
        };
        var etch = _ready.Count > 0 ? "READY" : _open.Count > 0 ? "OPEN" : _seen ? "CLOSED" : "IDLE";
        var authentication = auth switch
        {
            SasAuthState.AuthIdle => "IDLE",
            SasAuthState.CertificateReceived => "CERTIFICATE_RECEIVED",
            SasAuthState.ChallengeSent => "CHALLENGE_SENT",
            SasAuthState.LoginReceived => "LOGIN_RECEIVED",
            SasAuthState.Authenticated => "AUTHENTICATED",
            SasAuthState.CertificateRejected => "CERTIFICATE_REJECTED",
            SasAuthState.LoginRejected => "LOGIN_REJECTED",
            _ => "UNKNOWN"
        };
        var transport = bcl is null && _open.Count == 0 ? (_seen ? "DISCONNECTED" : "IDLE") : "CONNECTED";
        return new(transport, link, etch, authentication, _am.Phase, _rhmi.Phase, _cds.Phase,
            watchdog?.ToString() ?? "NOT_APPLICABLE", _rhmi.Claim);
    }
}
