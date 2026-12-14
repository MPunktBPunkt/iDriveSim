namespace iDriveSim.Bcl.Etch;

internal static class LabEnv
{
    public static bool IsTruthy(string? raw) =>
        !string.IsNullOrWhiteSpace(raw)
        && raw is not ("0" or "false" or "False" or "no" or "off" or "OFF" or "NO");
}