using iDriveSim.Bcl.Etch;
using iDriveSim.Bcl.Etch.Cds;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

[Collection("profile environment")]
public class CdsLabTests
{
    private static byte[] Sub(string property, int handle = 9) => EncodeTopStruct(
        CdsAddPropertyChangedEventHandler, [
            (MessageId, EncodeIntValue(1, forceI64: true)),
            (Handle, EncodeIntValue(handle)),
            (Ident, EncodeString("42")),
            (PropertyName, EncodeString(property))]);

    [Fact]
    public void Post_value_pushes_one_event_per_subscriber_and_getProperty_sees_it()
    {
        var stub = new EtchSasStub(FixedChallenge, timing: new(CdsPushMs: 300), requireAuthenticatedEtch: false);
        stub.Lab!.Scenario.Stop();
        stub.Lab.EnableLabPushMode();
        var keys = stub.CdsValues.Keys.ToHashSet(StringComparer.Ordinal);
        Assert.True(CdsLabRuntime.TryParsePostBody("""{"driving.speedActual":{"speedActual":0}}""", keys, out var p, out _));
        stub.OnEtchData(10, Sub("driving.speedActual", handle: 9));
        stub.OnEtchData(11, Sub("driving.speedActual", handle: 10));
        Assert.Equal(2, stub.SubscriptionCounts()["driving.speedActual"]);
        stub.Lab.EnqueueSet(p, pushNow: true);
        stub.Lab.BeginTick();
        var events = stub.CdsTick().ToList();
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Contains("\"speedActual\":0", TryExtractStringField(e.Body, PropertyValue)!));
        var get = EncodeTopStruct(CdsGetPropertyAsync, [
            (MessageId, EncodeIntValue(2, forceI64: true)),
            (Handle, EncodeIntValue(9)),
            (PropertyName, EncodeString("driving.speedActual"))]);
        var replies = stub.OnEtchData(10, get).ToList();
        Assert.Contains("\"speedActual\":0", TryExtractStringField(replies[1], PropertyValue)!);
    }

    [Fact]
    public void Stadt_scenario_speed_and_longitudinal_accel_agree_within_5_cents()
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["driving.speedActual"] = """{"speedActual":0}""",
            ["driving.speedDisplayed"] = """{"speedDisplayed":0}""",
            ["driving.acceleration"] = """{"acceleration":{"lateral":0,"longitudinal":0}}""",
            ["driving.acceleratorPedal"] = """{"acceleratorPedal":{"position":0,"ecoPosition":0}}""",
            ["driving.brakeContact"] = """{"brakeContact":0}""",
            ["driving.clutchPedal"] = """{"clutchPedal":{"position":0}}""",
            ["engine.RPMSpeed"] = """{"RPMSpeed":830}""",
            ["driving.gear"] = """{"gear":0}""",
        };
        var lab = new CdsLabRuntime(dict);
        lab.Scenario.Start("stadt", 1);
        const double dt = 0.3;
        lab.Scenario.Seek(0);
        lab.BeginTick();
        for (var step = 1; step <= 1000; step++) // 5 min @ 0.3 s
        {
            var t = step * dt;
            lab.Scenario.Seek(t);
            lab.BeginTick();
            var targetNow = lab.Scenario.TargetSpeedKmh(t, out _);
            var targetPrev = lab.Scenario.TargetSpeedKmh(t - dt, out _);
            var expected = (targetNow - targetPrev) / 3.6 / dt;
            using var doc = System.Text.Json.JsonDocument.Parse(dict["driving.acceleration"]);
            var longA = doc.RootElement.GetProperty("acceleration").GetProperty("longitudinal").GetDouble();
            if (Math.Abs(targetNow - targetPrev) > 0.3)
                Assert.True(Math.Abs(longA - expected) < 0.06,
                    $"t={t:F1} long={longA:F2} expected={expected:F2}");
        }
    }

    [Fact]
    public void Odometer_tracks_speed_times_time_within_one_percent()
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["driving.speedActual"] = """{"speedActual":0}""",
            ["driving.odometer"] = """{"odometer":100000}""",
            ["driving.acceleratorPedal"] = """{"acceleratorPedal":{"position":0,"ecoPosition":0}}""",
            ["driving.brakeContact"] = """{"brakeContact":0}""",
            ["driving.clutchPedal"] = """{"clutchPedal":{"position":0}}""",
            ["engine.RPMSpeed"] = """{"RPMSpeed":830}""",
            ["driving.gear"] = """{"gear":0}""",
            ["driving.acceleration"] = """{"acceleration":{"lateral":0,"longitudinal":0}}""",
        };
        var lab = new CdsLabRuntime(dict);
        lab.Scenario.Start("autobahn", 10);
        var startKm = lab.Model.OdometerKm;
        lab.Scenario.Seek(600);
        lab.BeginTick();
        var integrated = lab.Model.TripMeters;
        using var doc = System.Text.Json.JsonDocument.Parse(dict["driving.odometer"]);
        var odoM = doc.RootElement.GetProperty("odometer").GetInt32();
        var deltaKm = lab.Model.OdometerKm - startKm;
        Assert.True(Math.Abs(integrated - deltaKm * 1000) < integrated * 0.01 + 5);
        Assert.True(odoM > 100000);
    }

    [Fact]
    public void Navi_route_gps_follows_speed_and_heading()
    {
        var route = CdsRoutePath.TryLoadDefaultRostock();
        Assert.NotNull(route);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["driving.speedActual"] = """{"speedActual":0}""",
            ["driving.acceleration"] = """{"acceleration":{"lateral":0,"longitudinal":0}}""",
            ["driving.acceleratorPedal"] = """{"acceleratorPedal":{"position":0,"ecoPosition":0}}""",
            ["driving.brakeContact"] = """{"brakeContact":0}""",
            ["driving.clutchPedal"] = """{"clutchPedal":{"position":0}}""",
            ["engine.RPMSpeed"] = """{"RPMSpeed":830}""",
            ["driving.gear"] = """{"gear":1}""",
            ["navigation.GPSPosition"] = """{"GPSPosition":{"latitude":54.08,"longitude":12.14}}""",
            ["navigation.GPSExtendedInfo"] = """{"GPSExtendedInfo":{"altitude":45,"heading":0,"quality":416,"speed":0}}""",
        };
        var lab = new CdsLabRuntime(dict);
        lab.Scenario.Start("navi-route", 1);
        double prevLat = 0, prevLon = 0;
        double prevDist = 0;
        for (var sec = 5; sec <= 120; sec += 5)
        {
            lab.Scenario.Seek(sec);
            lab.BeginTick();
            using var pos = System.Text.Json.JsonDocument.Parse(dict["navigation.GPSPosition"]);
            var lat = pos.RootElement.GetProperty("GPSPosition").GetProperty("latitude").GetDouble();
            var lon = pos.RootElement.GetProperty("GPSPosition").GetProperty("longitude").GetDouble();
            if (prevLat != 0)
            {
                var dLat = (lat - prevLat) * 111_000;
                var dLon = (lon - prevLon) * 111_000 * Math.Cos(lat * Math.PI / 180);
                var dist = Math.Sqrt(dLat * dLat + dLon * dLon);
                var kmh = lab.Model.SpeedKmh;
                var expected = kmh / 3.6 * 5;
                Assert.True(dist < expected * 1.35 + 8, $"sec={sec} dist={dist:F0}m speed={kmh:F0}");
                Assert.True(dist + 2 > prevDist * 0.3);
            }
            using var ext = System.Text.Json.JsonDocument.Parse(dict["navigation.GPSExtendedInfo"]);
            var heading = ext.RootElement.GetProperty("GPSExtendedInfo").GetProperty("heading").GetDouble();
            Assert.InRange(heading, 0, 360);
            prevLat = lat;
            prevLon = lon;
            prevDist = lab.Scenario.TargetSpeedKmh(sec, out var dm);
            _ = dm;
        }
    }

    [Fact]
    public void Thousand_queued_posts_during_ticks_keep_monotonic_message_ids()
    {
        var stub = new EtchSasStub(FixedChallenge, timing: new(CdsPushMs: 50), requireAuthenticatedEtch: false);
        stub.Lab!.Scenario.Stop();
        stub.Lab.EnableLabPushMode();
        stub.OnEtchData(10, Sub("driving.speedActual"));
        var keys = stub.CdsValues.Keys.ToHashSet(StringComparer.Ordinal);
        long prev = 0;
        for (var i = 0; i < 1000; i++)
        {
            CdsLabRuntime.TryParsePostBody($"{{\"driving.speedActual\":{{\"speedActual\":{i % 80}}}}}", keys, out var p, out _);
            stub.Lab.EnqueueSet(p, pushNow: true);
            foreach (var (_, body) in stub.CdsTick())
            {
                var n = TryExtractMessageId(body);
                Assert.NotNull(n);
                Assert.True(n > prev);
                prev = n.Value;
            }
        }
    }

    private static byte[] FixedChallenge => [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
}