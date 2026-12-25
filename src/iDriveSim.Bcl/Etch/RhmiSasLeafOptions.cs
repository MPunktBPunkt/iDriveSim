namespace iDriveSim.Bcl.Etch;

/// <summary>Simulated SAS-APP-Leaf for RHMI digest authorization in <c>f20-field</c>.</summary>
public enum RhmiSasLeafMode
{
    /// <summary>Inherit legacy <see cref="RhmiResourcePolicy"/> lab/B3 behavior.</summary>
    LabTolerant = 0,
    Spotify,
    Smartthings,
}

public static class RhmiSasLeafOptions
{
    public const string Env = "IDRIVESIM_RHMI_SAS_LEAF";

    public static RhmiSasLeafMode Resolve(bool fieldProfile)
    {
        var raw = Environment.GetEnvironmentVariable(Env)?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(raw))
        {
            return fieldProfile ? RhmiSasLeafMode.Spotify : RhmiSasLeafMode.LabTolerant;
        }

        return raw switch
        {
            "spotify" => RhmiSasLeafMode.Spotify,
            "smartthings" => RhmiSasLeafMode.Smartthings,
            "lab" => RhmiSasLeafMode.LabTolerant,
            _ => throw new ArgumentException($"{Env} must be spotify, smartthings, or lab."),
        };
    }
}