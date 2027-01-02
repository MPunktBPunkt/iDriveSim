using System.Globalization;
using System.Text.Json;

namespace iDriveSim.Bcl.Etch.Cds;

public sealed class CdsVehicleModel
{
    private float _speedKmh;
    private float _prevSpeedKmh;
    private double _odometerKm = 144.466;
    private double _tripM;
    private float _avg2 = 6.6f;
    private int _gear;
    private double _lastSimT = -1;
    private double _distanceAlongRoute;
    private int _clutchPulseTicks;
    private int _prevGear;

    public float SpeedKmh => _speedKmh;
    public double OdometerKm => _odometerKm;
    public double TripMeters => _tripM;
    public const string Provenance = "SYNTHETIC";

    public void Tick(CdsScenarioEngine scenario, Dictionary<string, string> values, double simT, double dtSec)
    {
        if (dtSec <= 0 && _lastSimT >= 0) return;
        if (_lastSimT < 0) _lastSimT = simT;
        if (dtSec <= 0) dtSec = Math.Max(0.001, simT - _lastSimT);
        _lastSimT = simT;

        scenario.AdvanceRundgang(simT);
        var target = scenario.TargetSpeedKmh(simT, out _distanceAlongRoute);
        var targetPrev = scenario.TargetSpeedKmh(Math.Max(0, simT - dtSec), out _);
        _prevSpeedKmh = _speedKmh;
        if (scenario.HasManualSpeed)
            _speedKmh = scenario.ManualSpeedKmh;
        else if (scenario.ManualBrake)
            _speedKmh = Math.Max(0, _speedKmh - (float)(dtSec * 3.6));
        else if (scenario.ManualThrottle)
            _speedKmh += (float)(dtSec * 2);
        else
            _speedKmh = target;

        if (scenario.ActiveName == "navi-route" || scenario.ActiveName is "navi-falsch" or "navi-luecke")
        {
            _distanceAlongRoute = simT * Math.Max(5, _speedKmh) / 3.6;
            if (scenario.WrongTurn) _distanceAlongRoute += (simT - 60) * 15;
        }

        var longAccel = (target - targetPrev) / 3.6f / (float)Math.Max(dtSec, 0.05);
        var route = scenario.Route;
        double curve = 0;
        double lat = 54.0887, lon = 12.1405, heading = 0;
        if (route != null)
        {
            var dist = _distanceAlongRoute + scenario.GpsDistanceOffsetM;
            if (scenario.ActiveName is "navi-route" or "navi-falsch" or "navi-luecke")
            {
                (lat, lon, heading, curve) = route.Sample(dist);
            }
            else if (scenario.ActiveName == "stand")
            {
                (lat, lon, heading, _) = route.Sample(0);
            }
        }

        var lateral = (float)(curve * Math.Pow(Math.Max(_speedKmh, 1) / 3.6, 2));
        var pedals = scenario.PedalHints(simT, _speedKmh, longAccel,
            scenario.ManualThrottle, scenario.ManualBrake, scenario.ManualClutch);
        if (pedals.ClutchPulse) _clutchPulseTicks = 2;
        if (_clutchPulseTicks > 0) _clutchPulseTicks--;

        _prevGear = _gear;
        _gear = GearFromSpeed(_speedKmh);
        var gearShift = _gear != _prevGear;

        var distM = _speedKmh / 3.6f * (float)dtSec;
        _tripM += distM;
        _odometerKm += distM / 1000;
        _avg2 = Math.Clamp(_avg2 + (float)(_speedKmh > 5 ? 0.002 : -0.004), 4.5f, 12f);

        Set(values, "driving.speedActual", $"{{\"speedActual\":{_speedKmh.ToString("F1", CultureInfo.InvariantCulture)}}}");
        Set(values, "driving.speedDisplayed", $"{{\"speedDisplayed\":{(int)Math.Round(_speedKmh)}}}");
        Set(values, "driving.acceleration",
            FormattedAccel(lateral, longAccel));
        Set(values, "driving.acceleratorPedal",
            $"{{\"acceleratorPedal\":{{\"position\":{(int)pedals.Throttle},\"ecoPosition\":0}}}}");
        Set(values, "driving.brakeContact", pedals.Brake ? "{\"brakeContact\":23}" : "{\"brakeContact\":0}");
        var clutchPos = pedals.ClutchPulse || gearShift || _clutchPulseTicks > 0 || pedals.Standstill ? 1 : 0;
        Set(values, "driving.clutchPedal", $"{{\"clutchPedal\":{{\"position\":{clutchPos}}}}}");
        var rpm = _speedKmh < 1 ? 830 : 830 + (int)(_speedKmh * 38) + _gear * 120;
        Set(values, "engine.RPMSpeed", $"{{\"RPMSpeed\":{rpm}}}");
        Set(values, "driving.gear", $"{{\"gear\":{_gear}}}");
        Set(values, "driving.odometer", $"{{\"odometer\":{(int)Math.Round(_odometerKm * 1000)}}}");
        var fuelRange = Math.Max(30, (int)(650 - _odometerKm * 0.01));
        var tank = Math.Clamp(45 - (int)(_tripM / 5000), 8, 60);
        Set(values, "sensors.fuel", $"{{\"fuel\":{{\"range\":{fuelRange},\"reserve\":0,\"tanklevel\":{tank}}}}}");
        var cons = (int)(3500 + _speedKmh * 120);
        Set(values, "engine.consumption", $"{{\"consumption\":{cons}}}");
        Set(values, "driving.averageConsumption",
            $"{{\"averageConsumption\":{{\"averageConsumption1\":5.9,\"averageConsumption2\":{_avg2.ToString("F1", CultureInfo.InvariantCulture)},\"unit\":1}}}}");

        var oil = scenario.WarmOilC(simT);
        var water = scenario.WarmWaterC(simT);
        Set(values, "engine.temperature",
            $"{{\"temperature\":{{\"engine\":{water.ToString("F0", CultureInfo.InvariantCulture)},\"oil\":{oil.ToString("F0", CultureInfo.InvariantCulture)}}}}}");

        if (scenario.GpsTransmitting(simT))
        {
            var speedCms = (long)Math.Round(_speedKmh / 0.036);
            Set(values, "navigation.GPSPosition",
                $"{{\"GPSPosition\":{{\"latitude\":{lat.ToString("F6", CultureInfo.InvariantCulture)},\"longitude\":{lon.ToString("F6", CultureInfo.InvariantCulture)}}}}}");
            var head = heading % 360;
            if (head < 0) head += 360;
            Set(values, "navigation.GPSExtendedInfo",
                $"{{\"GPSExtendedInfo\":{{\"altitude\":45,\"heading\":{head.ToString("F4", CultureInfo.InvariantCulture)},\"quality\":416,\"speed\":{speedCms}}}}}");
        }

        if (scenario.ActiveName == "rundgang") ApplyRundgang(values, scenario.RundgangStep);
    }

    private static void ApplyRundgang(Dictionary<string, string> values, int step)
    {
        var doors = "{\"doors\":{\"driver\":0,\"passenger\":0,\"driverRear\":0,\"passengerRear\":0}}";
        var belt = "{\"seatbelt\":{\"driverFront\":0,\"passengerFront\":0,\"driverRear\":0,\"passengerRear\":0,\"centerRear\":0}}";
        switch (step)
        {
            case 0: doors = "{\"doors\":{\"driver\":1,\"passenger\":0,\"driverRear\":0,\"passengerRear\":0}}"; break;
            case 1: doors = "{\"doors\":{\"driver\":0,\"passenger\":1,\"driverRear\":0,\"passengerRear\":0}}"; break;
            case 2: Set(values, "sensors.trunk", "{\"trunk\":1}"); break;
            case 3: belt = "{\"seatbelt\":{\"driverFront\":1,\"passengerFront\":0,\"driverRear\":0,\"passengerRear\":0,\"centerRear\":0}}"; break;
            case 4: Set(values, "sensors.PDCStatus", "{\"PDCStatus\":1}"); break;
        }
        Set(values, "sensors.doors", doors);
        Set(values, "sensors.seatbelt", belt);
    }

    private static int GearFromSpeed(float kmh) => kmh < 1 ? 0 : kmh < 25 ? 1 : kmh < 45 ? 2 : kmh < 70 ? 3 : kmh < 95 ? 4 : kmh < 120 ? 5 : 6;

    private static string FormattedAccel(float lateral, float longitudinal) =>
        $"{{\"acceleration\":{{\"lateral\":{lateral.ToString("F2", CultureInfo.InvariantCulture)},\"longitudinal\":{longitudinal.ToString("F2", CultureInfo.InvariantCulture)}}}}}";

    private static void Set(Dictionary<string, string> values, string key, string json)
    {
        if (values.ContainsKey(key)) values[key] = json;
    }

    public static bool TryMergeProperty(string key, JsonElement payload, out string json)
    {
        json = payload.GetRawText();
        if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(Leaf(key), out _))
            return true;
        if (key == "driving.speedActual" && payload.TryGetProperty("speedActual", out _))
            return true;
        return payload.ValueKind == JsonValueKind.Object;
    }

    private static string Leaf(string key) => key[(key.LastIndexOf('.') + 1)..];
}