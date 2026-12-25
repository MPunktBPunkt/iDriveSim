namespace iDriveSim.Bcl.Etch;

/// <summary>
/// When active (or <c>f20-field</c> profile), <c>rhmi_addActionEventHandler</c> without
/// <c>actionId</c> yields F20-shaped <c>ServiceException</c> (<c>HU_EXCEPTION</c>).
/// </summary>
public static class RhmiStrictHandlersOptions
{
    public const string Env = "IDRIVESIM_RHMI_STRICT_HANDLERS";

    public static bool Active =>
        LabEnv.IsTruthy(Environment.GetEnvironmentVariable(Env));
}