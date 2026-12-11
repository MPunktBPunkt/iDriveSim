namespace iDriveSim.Hosting;

/// <summary>Env gates for real BlueZ pairing from the HU preview.</summary>
public static class LabBtOptions
{
    public const string RealBtEnv = "IDRIVESIM_REAL_BT";
    public const string ConnectTimeoutEnv = "IDRIVESIM_BT_CONNECT_TIMEOUT_SEC";
    /// <summary>Force tcp-fake lab phone for every peer (overrides fixture connectMode).</summary>
    public const string LabPhoneEnv = "IDRIVESIM_LAB_PHONE";
    /// <summary>Reject Etch until phone completes BCL HANDSHAKE + OPEN 4004 (iDriveLab parity).</summary>
    public const string StrictBclEnv = "IDRIVESIM_STRICT_BCL";

    public static bool StrictBclEnabled =>
        IsTruthy(Environment.GetEnvironmentVariable(StrictBclEnv));

    public static bool IsRealBtEnabled =>
        IsTruthy(Environment.GetEnvironmentVariable(RealBtEnv));

    public static bool ForceLabPhoneTcp =>
        IsTruthy(Environment.GetEnvironmentVariable(LabPhoneEnv));

    public static TimeSpan ConnectTimeout
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(ConnectTimeoutEnv);
            if (int.TryParse(raw, out var sec) && sec > 0)
            {
                return TimeSpan.FromSeconds(sec);
            }

            // AAIdrive often opens SPP tens of seconds after ACL (MyBMW first).
            return TimeSpan.FromSeconds(120);
        }
    }

    private static bool IsTruthy(string? value) =>
        value is not null
        && (value == "1"
            || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || value.Equals("on", StringComparison.OrdinalIgnoreCase));
}
