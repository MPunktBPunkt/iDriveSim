namespace iDriveSim.Bcl.Etch;

/// <summary>
/// B3 Field Music NP spine assist on the HU stub (layout seed, AV grant, bootstrap without <c>rhmi_create</c>).
/// </summary>
public static class F20MusicSpineOptions
{
    public const string Env = "IDRIVESIM_F20_MUSIC_SPINE";

    /// <summary>On unless <c>IDRIVESIM_F20_MUSIC_SPINE=0|false|no|off</c>.</summary>
    public static bool Enabled
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(Env);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return true;
            }

            if (raw is "0"
                || raw.Equals("false", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("no", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return raw is "1"
                || raw.Equals("true", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("on", StringComparison.OrdinalIgnoreCase);
        }
    }
}