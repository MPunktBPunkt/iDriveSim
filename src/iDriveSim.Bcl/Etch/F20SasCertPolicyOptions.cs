namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Optional F20-observed SAS certificate gate (MEASURED 2026-12-11 vs real NBT at D4:36:39:CF:E1:B5).
/// </summary>
public static class F20SasCertPolicyOptions
{
    public const string Env = "IDRIVESIM_F20_SAS_CERT_POLICY";

    public enum Policy
    {
        /// <summary>Lab default: always issue challenge (AcceptAny / legacy Strict login-only).</summary>
        Off,
        /// <summary>Reject with F20 <c>Certificate is invalid or expired.</c> when PKIX/trust fails.</summary>
        Observed,
        /// <summary>Reject only unparseable or expired leaves (still issues challenge for untrusted chains).</summary>
        StrictDates,
        /// <summary>
        /// Issue challenge only for F20 Kit-merge wire class (6774 B / known SHA); other blobs → F20 rejection.
        /// </summary>
        AuthorizedWire,
    }

    public static Policy Active
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(Env);
            if (string.IsNullOrWhiteSpace(raw) || raw.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return Policy.Off;
            }

            if (raw.Equals("observed", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("f20", StringComparison.OrdinalIgnoreCase))
            {
                return Policy.Observed;
            }

            if (raw.Equals("strict-dates", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("dates", StringComparison.OrdinalIgnoreCase))
            {
                return Policy.StrictDates;
            }

            if (raw.Equals("authorized_wire", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("authorized-wire", StringComparison.OrdinalIgnoreCase)
                || raw.Equals("authorized", StringComparison.OrdinalIgnoreCase))
            {
                return Policy.AuthorizedWire;
            }

            return Policy.Off;
        }
    }
}