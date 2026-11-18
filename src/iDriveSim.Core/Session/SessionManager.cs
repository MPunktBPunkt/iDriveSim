namespace iDriveSim.Core.Session;

public sealed class SessionManager
{
    private readonly object _gate = new();
    private readonly Dictionary<string, SimulatorSession> _sessions = new();

    public SimulatorSession Create(string? id = null)
    {
        lock (_gate)
        {
            var session = new SimulatorSession(id ?? Guid.NewGuid().ToString("N"));
            _sessions[session.Id] = session;
            return session;
        }
    }

    public SimulatorSession? Get(string id)
    {
        lock (_gate)
        {
            return _sessions.TryGetValue(id, out var s) ? s : null;
        }
    }

    public IReadOnlyList<SimulatorSession> List()
    {
        lock (_gate)
        {
            return _sessions.Values.OrderByDescending(s => s.CreatedAt).ToList();
        }
    }

    public SimulatorSession? Active =>
        List().FirstOrDefault(s => s.Phase is SessionPhase.Connecting or SessionPhase.Negotiating or SessionPhase.Ready);

    public void ClearClosed()
    {
        lock (_gate)
        {
            foreach (var id in _sessions.Where(kv => kv.Value.Phase is SessionPhase.Closed or SessionPhase.Faulted).Select(kv => kv.Key).ToList())
            {
                _sessions.Remove(id);
            }
        }
    }
}
