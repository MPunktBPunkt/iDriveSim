namespace iDriveSim.Bcl.Etch;

/// <summary>
/// When active, <c>rhmi_*</c> / <c>cds_*</c> / <c>am_*</c> Etch RPCs require <see cref="SasAuthState.Authenticated"/>
/// (F20 tunnel-ping without SAS → <c>param handle is invalid.</c>).
/// </summary>
public static class EtchRequireSasOptions
{
    public const string Env = "IDRIVESIM_ETCH_REQUIRE_SAS";

    public static bool Active
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(Env);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            if (raw.Equals("0", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("false", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return raw.Equals("1", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("true", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("on", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("f20", StringComparison.OrdinalIgnoreCase);
        }
    }
}