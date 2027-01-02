namespace iDriveSim.Bcl.Etch.Cds;

public sealed class CdsScenarioEngine
{
    private readonly TimeProvider _clock;
    private readonly CdsRoutePath? _rostock;
    private long _epochTicks = -1;
    private long _pausedTicks;
    private long _pauseStartTicks = -1;
    private double _timeScale = 1;
    private string? _name;
    private double _manualSpeedKmh = double.NaN;
    private bool _manualThrottle;
    private bool _manualBrake;
    private bool _manualClutch;
    private bool _releaseManualScenario;
    private int _rundgangStep;
    private double _wrongTurnAtM = 1000;
    private bool _tookWrongTurn;
    private double _gpsGapStartSec = double.NaN;
    private double _gpsGapEndSec;
    private double _gpsOffsetM;
    private double _stillAfterSec = 30;
    private bool _cdsSilent;

    public CdsScenarioEngine(TimeProvider? clock = null, CdsRoutePath? rostock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _rostock = rostock ?? CdsRoutePath.TryLoadDefaultRostock();
    }

    public string? ActiveName => _name;
    public double TimeScale => _timeScale;
    public bool IsPaused => _pauseStartTicks >= 0;
    public bool IsRunning => _name != null;
    public bool RequiresTick => IsRunning && !_cdsSilent;
    public bool CdsSilent => _cdsSilent;
    public bool ManualOverride => !_releaseManualScenario
        && (!double.IsNaN(_manualSpeedKmh) || _manualThrottle || _manualBrake || _manualClutch);

    public void Start(string name, double speed = 1)
    {
        _name = name.Trim().ToLowerInvariant();
        _timeScale = Math.Clamp(speed, 1, 10);
        _epochTicks = _clock.GetTimestamp();
        _pausedTicks = 0;
        _pauseStartTicks = -1;
        _cdsSilent = false;
        _gpsGapStartSec = double.NaN;
        _tookWrongTurn = false;
        _rundgangStep = 0;
        _releaseManualScenario = false;
        ApplyScenarioDefaults();
    }

    public void Stop()
    {
        _name = null;
        _epochTicks = -1;
        _cdsSilent = false;
    }

    public void Pause()
    {
        if (!IsRunning || IsPaused) return;
        _pauseStartTicks = _clock.GetTimestamp();
    }

    public void Resume()
    {
        if (_pauseStartTicks < 0) return;
        _pausedTicks += _clock.GetTimestamp() - _pauseStartTicks;
        _pauseStartTicks = -1;
    }

    public void Seek(double simSeconds)
    {
        if (!IsRunning) return;
        var freq = _clock.TimestampFrequency;
        _epochTicks = _clock.GetTimestamp() - (long)(simSeconds * _timeScale * freq);
        _pausedTicks = 0;
        _pauseStartTicks = -1;
    }

    public void SetTimeScale(double speed) => _timeScale = Math.Clamp(speed, 1, 10);

    public void SetManual(double? speedKmh, bool? throttle, bool? brake, bool? clutch, bool release)
    {
        if (release)
        {
            _releaseManualScenario = true;
            _manualSpeedKmh = double.NaN;
            _manualThrottle = _manualBrake = _manualClutch = false;
            return;
        }
        _releaseManualScenario = false;
        if (speedKmh is { } s) _manualSpeedKmh = s;
        if (throttle is { } t) _manualThrottle = t;
        if (brake is { } b) _manualBrake = b;
        if (clutch is { } c) _manualClutch = c;
    }

    public double SimSeconds
    {
        get
        {
            if (_epochTicks < 0) return 0;
            var now = _pauseStartTicks >= 0 ? _pauseStartTicks : _clock.GetTimestamp();
            var elapsed = now - _epochTicks - _pausedTicks;
            return Math.Max(0, elapsed * _timeScale / _clock.TimestampFrequency);
        }
    }

    public bool ManualThrottle => _manualThrottle;
    public bool ManualBrake => _manualBrake;
    public bool ManualClutch => _manualClutch;
    public bool HasManualSpeed => !double.IsNaN(_manualSpeedKmh);
    public float ManualSpeedKmh => (float)_manualSpeedKmh;

    public float TargetSpeedKmh(double t, out double routeDistanceM)
    {
        routeDistanceM = 0;
        if (_cdsSilent) return 0;
        if (!double.IsNaN(_manualSpeedKmh)) return (float)_manualSpeedKmh;

        var name = _name ?? "stand";
        return name switch
        {
            "stand" => 0,
            "stadt" => StadtSpeed(t, ref routeDistanceM),
            "autobahn" => AutobahnSpeed(t, ref routeDistanceM),
            "notbremsung" => NotbremsungSpeed(t),
            "warmfahren" => WarmSpeed(t, ref routeDistanceM),
            "rundgang" => 0,
            "navi-route" or "navi-falsch" or "navi-luecke" => NaviRouteSpeed(t, ref routeDistanceM),
            "cds-still" => CdsStillSpeed(t),
            _ => 0,
        };
    }

    public bool GpsTransmitting(double t)
    {
        if (_name == "cds-still" && t >= _stillAfterSec) return false;
        if (_name == "navi-luecke")
        {
            if (double.IsNaN(_gpsGapStartSec)) _gpsGapStartSec = 45;
            _gpsGapEndSec = _gpsGapStartSec + 8;
            if (t >= _gpsGapStartSec && t < _gpsGapEndSec) return false;
            if (t >= _gpsGapEndSec && _gpsOffsetM < 1) _gpsOffsetM = 15;
        }
        return !_cdsSilent;
    }

    public double GpsDistanceOffsetM => _gpsOffsetM;

    public bool WrongTurn => _name == "navi-falsch" && _tookWrongTurn;

    public int RundgangStep => _rundgangStep;

    public void AdvanceRundgang(double t)
    {
        if (_name != "rundgang") return;
        _rundgangStep = (int)(t / 4) % 5;
    }

    public float WarmOilC(double t) => _name == "warmfahren" ? (float)Math.Min(95, 55 + t * 0.35) : 67;
    public float WarmWaterC(double t) => _name == "warmfahren" ? (float)Math.Min(98, 50 + t * 0.4) : 68;

    private void ApplyScenarioDefaults()
    {
        _wrongTurnAtM = 1000;
        _stillAfterSec = 30;
        if (_name == "navi-luecke") _gpsGapStartSec = 45;
    }

    private float CdsStillSpeed(double t)
    {
        if (t >= _stillAfterSec) _cdsSilent = true;
        return t < 10 ? (float)Math.Min(40, t * 4) : 20;
    }

    private float NotbremsungSpeed(double t)
    {
        const float v0 = 80;
        var decelT = v0 / (0.9f * 9.81f * 3.6f);
        if (t >= decelT) return 0;
        return Math.Max(0, v0 - 0.9f * 9.81f * 3.6f * (float)t);
    }

    private float WarmSpeed(double t, ref double distM)
    {
        distM = t * 50 / 3.6 * 0.5;
        return t < 180 ? (float)Math.Min(60, 5 + t * 0.3) : 40;
    }

    private float AutobahnSpeed(double t, ref double distM)
    {
        var kmh = t < 25 ? (float)Math.Min(130, 5 + t * 5) : 130;
        distM = IntegrateDistance(t, kmh);
        return kmh;
    }

    private static readonly (double T, float V)[] StadtKeyframes =
    [
        (0, 0), (8, 32), (15, 45), (22, 28), (35, 28), (42, 0), (50, 0), (55, 39),
        (90, 50), (98, 0), (105, 0), (120, 38), (300, 38),
    ];

    private float StadtSpeed(double t, ref double distM)
    {
        var kmh = SampleKeyframes(t, StadtKeyframes);
        distM = IntegrateKeyframes(t, StadtKeyframes);
        return kmh;
    }

    private static float SampleKeyframes(double t, (double T, float V)[] keys)
    {
        if (t <= keys[0].T) return keys[0].V;
        for (var i = 1; i < keys.Length; i++)
        {
            if (t <= keys[i].T)
            {
                var (t0, v0) = keys[i - 1];
                var (t1, v1) = keys[i];
                var u = t1 > t0 ? (t - t0) / (t1 - t0) : 0;
                return v0 + (v1 - v0) * (float)u;
            }
        }
        return keys[^1].V;
    }

    private static double IntegrateKeyframes(double t, (double T, float V)[] keys)
    {
        double m = 0;
        for (var i = 1; i < keys.Length && keys[i - 1].T < t; i++)
        {
            var t0 = keys[i - 1].T;
            var t1 = Math.Min(t, keys[i].T);
            if (t1 <= t0) continue;
            m += (keys[i - 1].V + SampleKeyframes(t1, keys)) * 0.5 * (t1 - t0) / 3.6;
            if (t <= keys[i].T) break;
        }
        return m;
    }

    private float NaviRouteSpeed(double t, ref double distM)
    {
        var kmh = t < 12 ? (float)Math.Min(50, t * 4) : 42;
        distM = t * kmh / 3.6;
        if (_name == "navi-falsch" && distM >= _wrongTurnAtM) _tookWrongTurn = true;
        if (_rostock != null && distM > _rostock.LengthMeters * 0.95) kmh = 0;
        return kmh;
    }

    private static double IntegrateDistance(double t, float kmh) => t * kmh / 3.6;

    private static double IntegratePiecewise(double t)
    {
        double m = 0;
        void seg(double t0, double t1, float v) { if (t > t0) m += (Math.Min(t, t1) - t0) * v / 3.6; }
        seg(0, 8, 16); seg(8, 15, 32); seg(15, 22, 45); seg(22, 35, 28);
        seg(42, 55, 0); seg(55, 90, 50); seg(98, 120, 0); seg(120, 200, 38);
        return m;
    }

    public CdsRoutePath? Route => _rostock;

    public (float Throttle, bool Brake, bool ClutchPulse, bool Standstill) PedalHints(
        double t, float kmh, float longAccelMs2, bool manualThrottle, bool manualBrake, bool manualClutch)
    {
        if (manualClutch) return (0, manualBrake, true, kmh < 0.5f);
        if (manualBrake) return (0, true, false, kmh < 0.5f);
        if (manualThrottle) return (35, false, false, false);

        if (_name == "stand")
        {
            var tap = (t % 12) switch { < 0.05 => true, > 0.2 and < 0.35 => true, > 0.5 and < 0.7 => true, _ => false };
            return (tap ? 15f : 0, kmh < 0.5 && (t % 12) > 1, kmh < 0.5, kmh < 0.5f);
        }

        var throttle = longAccelMs2 > 0.1 ? Math.Min(85, 25 + longAccelMs2 * 8) : kmh > 2 ? 12f : 0f;
        var brake = longAccelMs2 < -0.8 || (kmh < 0.5 && t > 1);
        var clutch = kmh < 0.5 || Math.Abs(kmh - GearShiftKmh(kmh)) < 2;
        return (throttle, brake, clutch, kmh < 0.5f);
    }

    private static float GearShiftKmh(float kmh) => kmh < 20 ? 0 : kmh < 40 ? 20 : kmh < 60 ? 40 : 60;
}