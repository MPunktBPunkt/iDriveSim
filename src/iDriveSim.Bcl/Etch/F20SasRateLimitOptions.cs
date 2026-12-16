namespace iDriveSim.Bcl.Etch;

/// <summary>
/// F20 MEASURED: repeated <c>sas_certificate</c> with the same PKCS#7 after a rejection →
/// <c>Too many login attempts.</c> (iDriveLab inbox 20261211-174846 / 175549).
/// </summary>
public static class F20SasRateLimitOptions
{
    public const string Env = "IDRIVESIM_F20_SAS_RATE_LIMIT";

    /// <summary>Rate-limit repeat cert SHA when F20 cert policy is active; default off with lab AcceptAny.</summary>
    public static bool Active
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(Env);
            if (string.IsNullOrWhiteSpace(raw))
            {
                var policy = F20SasCertPolicyOptions.Active;
                return policy is F20SasCertPolicyOptions.Policy.Observed
                    or F20SasCertPolicyOptions.Policy.AuthorizedWire;
            }

            if (raw.Equals("0", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("false", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("off", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("no", StringComparison.OrdinalIgnoreCase))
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