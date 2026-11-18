using iDriveSim.Core.Logging;

namespace iDriveSim.Hosting.Tracing;

public interface ITraceSink
{
    void Write(TraceEvent traceEvent);
}

public sealed class InMemoryTraceSink : ITraceSink
{
    private readonly object _gate = new();
    private readonly List<TraceEvent> _events = new();

    public IReadOnlyList<TraceEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }
    }

    public void Write(TraceEvent traceEvent)
    {
        lock (_gate)
        {
            _events.Add(traceEvent);
        }
    }
}

public sealed class ConsoleTraceSink : ITraceSink
{
    public void Write(TraceEvent traceEvent)
    {
        var hex = string.IsNullOrEmpty(traceEvent.HexPreview) ? "" : $" hex={traceEvent.HexPreview}";
        Console.WriteLine($"{traceEvent.Timestamp:O} [{traceEvent.Direction}] {traceEvent.Category}: {traceEvent.Message}{hex}");
    }
}

public sealed class CompositeTraceSink : ITraceSink
{
    private readonly ITraceSink[] _sinks;
    public CompositeTraceSink(params ITraceSink[] sinks) => _sinks = sinks;
    public void Write(TraceEvent traceEvent)
    {
        foreach (var s in _sinks)
        {
            s.Write(traceEvent);
        }
    }
}
