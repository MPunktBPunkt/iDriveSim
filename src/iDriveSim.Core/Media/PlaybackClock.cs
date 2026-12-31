namespace iDriveSim.Core.Media;

public static class PlaybackClock
{
    public static int? ParseClockToSeconds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        var parts = trimmed.Split(':');
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var minutes)
            || !int.TryParse(parts[1], out var seconds)
            || minutes < 0 || seconds is < 0 or > 59)
        {
            return null;
        }

        return minutes * 60 + seconds;
    }

    public static string FormatSeconds(int totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        return $"{totalSeconds / 60}:{totalSeconds % 60:D2}";
    }
}