using System.Text.Json;
using iDriveSim.Bcl.Etch;
using iDriveSim.Bcl.Etch.Cds;

namespace iDriveSim.Hosting;

public sealed class CdsLabHub
{
    private readonly object _gate = new();
    private readonly List<EtchSasStub> _stubs = [];

    public void Register(EtchSasStub stub)
    {
        lock (_gate)
        {
            if (!_stubs.Contains(stub)) _stubs.Add(stub);
        }
    }

    public void Unregister(EtchSasStub stub)
    {
        lock (_gate) _stubs.Remove(stub);
    }

    public bool IsFieldProfile
    {
        get { lock (_gate) return _stubs.Any(s => s.FieldProfile); }
    }

    public EtchSasStub? Primary
    {
        get { lock (_gate) return _stubs.LastOrDefault(); }
    }

    private IReadOnlyList<EtchSasStub> SnapshotStubs()
    {
        lock (_gate) return _stubs.ToList();
    }

    public bool TryPostValues(string body, out string? error, out int statusCode)
    {
        error = null;
        statusCode = 200;
        if (IsFieldProfile)
        {
            statusCode = 409;
            error = "f20-field profile";
            return false;
        }
        var stub = Primary;
        if (stub?.Lab is null)
        {
            statusCode = 503;
            error = "no lab CDS session";
            return false;
        }
        var keys = stub.CdsValues.Keys.ToHashSet(StringComparer.Ordinal);
        if (!CdsLabRuntime.TryParsePostBody(body, keys, out var patches, out error))
        {
            statusCode = 400;
            return false;
        }
        foreach (var s in SnapshotStubs())
            s.Lab?.EnqueueSet(patches, pushNow: true);
        return true;
    }

    public object Snapshot()
    {
        var stub = Primary;
        if (stub?.Lab is null)
        {
            return new { scenario = (object?)null, subscribers = new { }, values = new { } };
        }
        var subs = stub.SubscriptionCounts();
        var scenario = stub.Lab.Scenario;
        return new
        {
            provenance = stub.Lab.Provenance,
            scenario = scenario.IsRunning
                ? new
                {
                    name = scenario.ActiveName,
                    paused = scenario.IsPaused,
                    timeScale = scenario.TimeScale,
                    simSeconds = scenario.SimSeconds,
                    speedKmh = stub.Lab.Model.SpeedKmh,
                    odometerKm = stub.Lab.Model.OdometerKm,
                }
                : null,
            subscribers = subs,
            values = stub.CdsValues.Where(kv => CdsPushCadence.IsSyntheticDriver(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value),
        };
    }

    public bool TryScenarioCommand(string body, out string? error, out int statusCode)
    {
        error = null;
        statusCode = 200;
        if (IsFieldProfile)
        {
            statusCode = 409;
            error = "f20-field profile";
            return false;
        }
        var stub = Primary;
        if (stub?.Lab is null)
        {
            statusCode = 503;
            error = "no lab CDS session";
            return false;
        }
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!stub.Lab.TryApplyScenarioCommand(doc.RootElement, out error))
            {
                statusCode = 400;
                return false;
            }
            foreach (var s in SnapshotStubs().Where(s => !ReferenceEquals(s, stub)))
            {
                if (s.Lab != null && stub.Lab.Scenario.ActiveName is { } name)
                    s.Lab.Scenario.Start(name, stub.Lab.Scenario.TimeScale);
            }
            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            statusCode = 400;
            return false;
        }
    }

    public void ApplyManualControl(double? speedKmh, bool? throttle, bool? brake, bool? clutch, bool release)
    {
        foreach (var s in SnapshotStubs())
            s.Lab?.Scenario.SetManual(speedKmh, throttle, brake, clutch, release);
        Primary?.Lab?.RequestWake();
    }
}