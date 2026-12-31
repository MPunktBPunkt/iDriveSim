namespace iDriveSim.Core.Media;

/// <summary>Lab-only now-playing UX (Web preview + optional wire replay).</summary>
public static class NowPlayingLabOptions
{
    public static bool DisplayCycleOnRotate => ReadBool("IDRIVESIM_NP_ROTATE_CYCLE", defaultValue: true);

    public static bool AutoCycleDisplay => ReadBool("IDRIVESIM_NP_AUTO_CYCLE", defaultValue: true);

    public static TimeSpan AutoCycleInterval => ReadSeconds("IDRIVESIM_NP_AUTO_CYCLE_SEC", defaultSeconds: 5);

    public static bool PlaybackSimulation => ReadBool("IDRIVESIM_PLAYBACK_SIM", defaultValue: true);

    private static bool ReadBool(string name, bool defaultValue) =>
        bool.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : defaultValue;

    private static TimeSpan ReadSeconds(string name, int defaultSeconds)
    {
        if (int.TryParse(Environment.GetEnvironmentVariable(name), out var sec) && sec > 0)
        {
            return TimeSpan.FromSeconds(sec);
        }

        return TimeSpan.FromSeconds(defaultSeconds);
    }
}