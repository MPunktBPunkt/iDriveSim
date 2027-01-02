using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace iDriveSim.Bcl.Etch.Cds;

public sealed class CdsLabRuntime
{
    private readonly Dictionary<string, string> _values;
    private readonly ConcurrentQueue<CdsWork> _queue = new();
    private readonly Channel<bool> _wake = Channel.CreateUnbounded<bool>();
    private readonly CdsScenarioEngine _scenario;
    private readonly CdsVehicleModel _model = new();
    private readonly Dictionary<string, string> _lastSent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _lastPushTicks = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;
    private HashSet<string>? _forcePush;
    private bool _labPushMode;
    private double _lastScenarioT = -1;

    public CdsLabRuntime(Dictionary<string, string> values, TimeProvider? clock = null)
    {
        _values = values;
        _clock = clock ?? TimeProvider.System;
        _scenario = new CdsScenarioEngine(_clock);
        var env = Environment.GetEnvironmentVariable("IDRIVESIM_CDS_SCENARIO");
        if (!string.IsNullOrWhiteSpace(env))
            _scenario.Start(env.Trim(), 1);
    }

    public ChannelReader<bool> WakeReader => _wake.Reader;
    public CdsScenarioEngine Scenario => _scenario;
    public CdsVehicleModel Model => _model;
    public IReadOnlyDictionary<string, string> Values => _values;
    public string Provenance => CdsVehicleModel.Provenance;

    public long NowTicks() => _clock.GetTimestamp();

    public bool RequiresPeriodicTick => _scenario.RequiresTick || _labPushMode;

    public void EnableLabPushMode() => _labPushMode = true;

    public void EnqueueSet(IReadOnlyDictionary<string, string> patches, bool pushNow)
    {
        _queue.Enqueue(new CdsWork(patches, pushNow));
        _wake.Writer.TryWrite(true);
    }

    public void RequestWake() => _wake.Writer.TryWrite(true);

    /// <summary>Apply queued writes and advance simulation. Call only from the connection writer.</summary>
    public void BeginTick()
    {
        while (_queue.TryDequeue(out var work))
        {
            foreach (var (k, v) in work.Patches)
            {
                if (_values.ContainsKey(k)) _values[k] = v;
            }
            if (work.PushNow)
            {
                _forcePush ??= new HashSet<string>(StringComparer.Ordinal);
                foreach (var k in work.Patches.Keys) _forcePush.Add(k);
            }
        }

        if (_scenario.IsRunning && !_scenario.CdsSilent)
        {
            var t = _scenario.SimSeconds;
            var dt = _lastScenarioT < 0 ? 0.3 : Math.Max(0.05, t - _lastScenarioT);
            _lastScenarioT = t;
            _model.Tick(_scenario, _values, t, dt);
        }
    }

    public bool ShouldPush(string property, long nowTicks)
    {
        if (_forcePush?.Contains(property) == true) return true;
        if (!_labPushMode && !_scenario.IsRunning) return false;
        if (!_values.TryGetValue(property, out var json)) return false;
        if (_lastSent.TryGetValue(property, out var prev) && prev == json
            && CdsPushCadence.IntervalMs(property) == 0)
            return false;

        var intervalMs = CdsPushCadence.IntervalMs(property);
        if (intervalMs <= 0)
            return !_lastSent.TryGetValue(property, out prev) || prev != json;

        var freq = _clock.TimestampFrequency;
        var last = _lastPushTicks.GetValueOrDefault(property);
        var elapsedMs = (nowTicks - last) * 1000 / freq;
        if (elapsedMs < intervalMs) return false;
        return !_lastSent.TryGetValue(property, out prev) || prev != json;
    }

    public void MarkPushed(string property, long nowTicks)
    {
        if (_values.TryGetValue(property, out var json))
            _lastSent[property] = json;
        _lastPushTicks[property] = nowTicks;
    }

    public void ClearForcePush() => _forcePush = null;

    public static bool TryParsePostBody(string body, IReadOnlySet<string> knownKeys, out Dictionary<string, string> patches, out string? error)
    {
        patches = new Dictionary<string, string>(StringComparer.Ordinal);
        error = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "root must be object";
                return false;
            }
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!knownKeys.Contains(prop.Name))
                {
                    error = $"unknown property {prop.Name}";
                    return false;
                }
                patches[prop.Name] = prop.Value.GetRawText();
            }
            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TryApplyScenarioCommand(JsonElement root, out string? error)
    {
        error = null;
        var action = root.TryGetProperty("action", out var a) ? a.GetString() : null;
        if (action is "pause" or "resume" or "stop")
        {
            if (action == "pause") _scenario.Pause();
            else if (action == "resume") _scenario.Resume();
            else _scenario.Stop();
            RequestWake();
            return true;
        }
        if (action == "seek" && root.TryGetProperty("seconds", out var sec))
        {
            _scenario.Seek(sec.GetDouble());
            RequestWake();
            return true;
        }
        if (root.TryGetProperty("name", out var nameEl))
        {
            var speed = root.TryGetProperty("speed", out var sp) ? sp.GetDouble() : 1;
            _scenario.Start(nameEl.GetString() ?? "stand", speed);
            EnableLabPushMode();
            RequestWake();
            return true;
        }
        error = "expected name or action";
        return false;
    }

    private readonly record struct CdsWork(IReadOnlyDictionary<string, string> Patches, bool PushNow);
}