namespace iDriveSim.Bcl.Etch;

/// <summary>
/// When active, <c>rhmi_setData</c> on a model not declared in the uploaded DESCRIPTION
/// (after <c>rhmi_initialize</c>) yields F20-shaped <c>ServiceException</c>.
/// </summary>
public static class RhmiStrictModelsOptions
{
    public const string Env = "IDRIVESIM_RHMI_STRICT_MODELS";

    public static bool Active =>
        LabEnv.IsTruthy(Environment.GetEnvironmentVariable(Env));
}