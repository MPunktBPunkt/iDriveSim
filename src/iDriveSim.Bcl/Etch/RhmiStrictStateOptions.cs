namespace iDriveSim.Bcl.Etch;

/// <summary>
/// F20-near <c>audioHmiState</c> gates for shell <c>setData</c> (env <c>IDRIVESIM_RHMI_STRICT_STATE</c>).
/// Opt-in via env; S1 MISSING rejection was removed (see docs/F20-FIELD-PARITY.md).
/// </summary>
public static class RhmiStrictStateOptions
{
    public const string Env = "IDRIVESIM_RHMI_STRICT_STATE";

    public static bool Resolve(bool fieldProfile)
    {
        var raw = Environment.GetEnvironmentVariable(Env);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return raw is "1" or "true" or "TRUE" or "yes" or "on";
    }
}