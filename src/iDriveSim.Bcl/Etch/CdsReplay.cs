using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>One measured timeline per connection. No interpolation, looping or wall-clock timestamps.</summary>
internal sealed class CdsReplay
{
    internal readonly record struct Subscriber(ushort Source, int Handle, string Property, string Ident);
    private sealed record Sample(long Us, string Property, string Json);
    private readonly List<Sample> _samples = [];
    private readonly HashSet<string> _tracks = [];
    private readonly Dictionary<Subscriber, long> _subscriptions = [];
    private readonly TimeProvider _clock;
    private long? _start;
    private int _next;

    public CdsReplay(string session, TimeProvider clock)
    {
        if (session is not ("075256" or "080626")) throw new ArgumentException("Unknown CDS replay session.");
        _clock = clock;
        using var stream = typeof(CdsReplay).Assembly.GetManifestResourceStream($"iDriveSim.Bcl.replay-{session}.jsonl")
            ?? throw new InvalidOperationException("Missing embedded CDS replay.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            using var doc = JsonDocument.Parse(line);
            var row = doc.RootElement;
            var sample = new Sample(row.GetProperty("us").GetInt64(), row.GetProperty("property").GetString()!,
                row.GetProperty("value").GetRawText());
            if (!CdsFieldProfile.TryGet(sample.Property, out _, out _) ||
                (_samples.Count == 0 ? sample.Us != 0 : sample.Us < _samples[^1].Us))
                throw new InvalidDataException("Invalid CDS track or time order.");
            _samples.Add(sample);
            _tracks.Add(sample.Property);
        }
        if (_samples.Count == 0) throw new InvalidDataException("Empty CDS replay.");
    }

    private long ElapsedUs => _start is long start ? _clock.GetElapsedTime(start).Ticks / 10 : 0;
    public bool Contains(string property) => _tracks.Contains(property);

    public void Subscribe(Subscriber subscriber)
    {
        var first = _start is null;
        _start ??= _clock.GetTimestamp();
        _subscriptions.TryAdd(subscriber, first ? 0 : ElapsedUs);
    }

    // Before playback a single get previews the first measurement without advancing time.
    public string? Read(string property)
    {
        if (_start is null) return _samples.First(s => s.Property == property).Json;
        var now = ElapsedUs;
        return _samples.LastOrDefault(s => s.Property == property && s.Us <= now)?.Json;
    }

    public IEnumerable<(Subscriber Target, string Json)> Due()
    {
        if (_start is null) yield break;
        var now = ElapsedUs;
        while (_next < _samples.Count && _samples[_next].Us <= now)
        {
            var sample = _samples[_next++];
            foreach (var (subscriber, since) in _subscriptions)
                if (subscriber.Property == sample.Property && since <= sample.Us)
                    yield return (subscriber, sample.Json);
        }
    }

    public void Close(ushort? source = null)
    {
        if (source is null) _subscriptions.Clear();
        else foreach (var sub in _subscriptions.Keys.Where(s => s.Source == source).ToArray())
            _subscriptions.Remove(sub);
        if (_subscriptions.Count != 0) return;
        _start = null;
        _next = 0;
    }
}
