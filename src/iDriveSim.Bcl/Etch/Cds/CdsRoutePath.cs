using System.Text.Json;

namespace iDriveSim.Bcl.Etch.Cds;

/// <summary>Polyline with cumulative arc length for position / heading / curvature.</summary>
public sealed class CdsRoutePath
{
    private readonly (double Lat, double Lon)[] _points;
    private readonly double[] _cumulativeM;

    private CdsRoutePath((double Lat, double Lon)[] points, double[] cumulativeM)
    {
        _points = points;
        _cumulativeM = cumulativeM;
    }

    public double LengthMeters => _cumulativeM.Length == 0 ? 0 : _cumulativeM[^1];
    public int PointCount => _points.Length;

    public static CdsRoutePath? TryLoadFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            return FromJson(doc.RootElement);
        }
        catch
        {
            return null;
        }
    }

    public static CdsRoutePath? TryLoadDefaultRostock()
    {
        var besideOutput = Path.Combine(AppContext.BaseDirectory, "fixtures/bmw/synthetic/route-rostock.json");
        return TryLoadFile(File.Exists(besideOutput) ? besideOutput : ResolveRepoFile("fixtures/bmw/synthetic/route-rostock.json"));
    }

    public static CdsRoutePath FromJson(JsonElement root)
    {
        var list = new List<(double, double)>();
        if (root.TryGetProperty("points", out var pts))
        {
            foreach (var p in pts.EnumerateArray())
            {
                list.Add((p.GetProperty("lat").GetDouble(), p.GetProperty("lon").GetDouble()));
            }
        }

        return FromPoints(list);
    }

    public static CdsRoutePath FromPoints(IReadOnlyList<(double Lat, double Lon)> list)
    {
        var pts = list.ToArray();
        var cum = new double[pts.Length];
        for (var i = 1; i < pts.Length; i++)
            cum[i] = cum[i - 1] + HaversineM(pts[i - 1], pts[i]);
        return new CdsRoutePath(pts, cum);
    }

    public (double Lat, double Lon, double HeadingDeg, double Curvature) Sample(double distanceM)
    {
        if (_points.Length == 0) return (54.0887, 12.1405, 0, 0);
        distanceM = Math.Clamp(distanceM, 0, LengthMeters);
        var idx = Array.BinarySearch(_cumulativeM, distanceM);
        if (idx < 0) idx = ~idx;
        idx = Math.Clamp(idx, 1, _points.Length - 1);
        var d0 = _cumulativeM[idx - 1];
        var d1 = _cumulativeM[idx];
        var t = d1 > d0 ? (distanceM - d0) / (d1 - d0) : 0;
        var a = _points[idx - 1];
        var b = _points[idx];
        var lat = a.Lat + (b.Lat - a.Lat) * t;
        var lon = a.Lon + (b.Lon - a.Lon) * t;
        var heading = BearingDeg(a, b);
        var curvature = EstimateCurvature(idx);
        return (lat, lon, heading, curvature);
    }

    private double EstimateCurvature(int idx)
    {
        if (idx < 2 || idx >= _points.Length) return 0;
        var a = _points[idx - 2];
        var b = _points[idx - 1];
        var c = _points[idx];
        var b1 = BearingRad(a, b);
        var b2 = BearingRad(b, c);
        var delta = NormalizeAngle(b2 - b1);
        var seg = HaversineM(a, b) + HaversineM(b, c);
        return seg < 1 ? 0 : Math.Abs(delta) / seg;
    }

    private static double HaversineM((double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        const double r = 6_371_000;
        var lat1 = a.Lat * Math.PI / 180;
        var lat2 = b.Lat * Math.PI / 180;
        var dLat = (b.Lat - a.Lat) * Math.PI / 180;
        var dLon = (b.Lon - a.Lon) * Math.PI / 180;
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    private static double BearingDeg((double Lat, double Lon) a, (double Lat, double Lon) b) =>
        BearingRad(a, b) * 180 / Math.PI;

    private static double BearingRad((double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        var lat1 = a.Lat * Math.PI / 180;
        var lat2 = b.Lat * Math.PI / 180;
        var dLon = (b.Lon - a.Lon) * Math.PI / 180;
        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return Math.Atan2(y, x);
    }

    private static double NormalizeAngle(double rad)
    {
        while (rad > Math.PI) rad -= 2 * Math.PI;
        while (rad < -Math.PI) rad += 2 * Math.PI;
        return rad;
    }

    internal static string? ResolveRepoFile(string relative)
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8; i++)
        {
            var cand = Path.GetFullPath(Path.Combine(dir, relative));
            if (File.Exists(cand)) return cand;
            var parent = Directory.GetParent(dir);
            if (parent is null) break;
            dir = parent.FullName;
        }
        return null;
    }
}