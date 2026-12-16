namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Block a second <c>sas_certificate</c> / <c>sas_login</c> while already <see cref="SasAuthState.Authenticated"/>
/// (F20 / iDriveLab 0.3.47+ after successful auto-login).
/// </summary>
public static class F20SasReloginOptions
{
    public const string Env = "IDRIVESIM_F20_SAS_BLOCK_RELOGIN";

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