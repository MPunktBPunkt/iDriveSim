namespace iDriveSim.Bcl.Etch.Cds;

public static class CdsPushCadence
{
    public const int FastMs = 300;
    public const int SlowMs = 1000;

    private static readonly HashSet<string> Fast = new(StringComparer.Ordinal)
    {
        "driving.speedActual",
        "driving.speedDisplayed",
        "engine.RPMSpeed",
        "driving.acceleration",
        "driving.acceleratorPedal",
        "driving.brakeContact",
        "driving.clutchPedal",
        "driving.gear",
    };

    private static readonly HashSet<string> Slow = new(StringComparer.Ordinal)
    {
        "navigation.GPSPosition",
        "navigation.GPSExtendedInfo",
    };

    public static bool IsSlow(string property) => Slow.Contains(property);

    public static int IntervalMs(string property) =>
        Fast.Contains(property) ? FastMs : Slow.Contains(property) ? SlowMs : 0;

    public static bool IsSyntheticDriver(string property) =>
        property.StartsWith("driving.", StringComparison.Ordinal)
        || property.StartsWith("engine.", StringComparison.Ordinal)
        || property.StartsWith("navigation.GPS", StringComparison.Ordinal)
        || property.StartsWith("sensors.fuel", StringComparison.Ordinal)
        || property.StartsWith("sensors.doors", StringComparison.Ordinal)
        || property.StartsWith("sensors.trunk", StringComparison.Ordinal)
        || property.StartsWith("sensors.seatbelt", StringComparison.Ordinal)
        || property.StartsWith("sensors.PDC", StringComparison.Ordinal);
}