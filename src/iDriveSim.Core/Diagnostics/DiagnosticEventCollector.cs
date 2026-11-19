namespace iDriveSim.Core.Diagnostics;

/// <summary>
/// In-memory diagnostics sink. Thread-safe via lock; intended for tests and later WS fan-out.
/// </summary>
public sealed class DiagnosticEventCollector : IDiagnosticEventSink
{
    private readonly object _gate = new();
    private readonly List<DiagnosticEvent> _events = new();
    private int _sequence;

    public void Publish(DiagnosticEvent diagnosticEvent)
    {
        ArgumentNullException.ThrowIfNull(diagnosticEvent);
        lock (_gate)
        {
            _events.Add(diagnosticEvent);
        }
    }

    public IReadOnlyList<DiagnosticEvent> Snapshot()
    {
        lock (_gate)
        {
            return _events.ToList();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _events.Clear();
        }
    }

    public string NextId(string prefix = "diag")
    {
        lock (_gate)
        {
            _sequence++;
            return $"{prefix}-{_sequence:D4}";
        }
    }
}
